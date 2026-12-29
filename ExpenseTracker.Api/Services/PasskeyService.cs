using System.Text.Json;
using System.Text.Json.Nodes;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Api.Services;

/// <summary>The WebAuthn library bound to the one address passkeys are valid for. Without an address the feature is off.</summary>
public sealed class PasskeyRelyingParty
{
    public Fido2? Library { get; }

    public PasskeyRelyingParty(IConfiguration config)
    {
        var configured = config["Passkeys:Origin"];
        if (string.IsNullOrWhiteSpace(configured)) return;
        if (!Uri.TryCreate(configured, UriKind.Absolute, out var origin) || origin.GetLeftPart(UriPartial.Authority) != configured
            || origin.Scheme != Uri.UriSchemeHttps && !(origin.Scheme == Uri.UriSchemeHttp && origin.Host == "localhost"))
            throw new InvalidOperationException("Passkeys__Origin must be the public address of the application without a path, for example https://expenses.example.com.");
        Library = new Fido2(new Fido2Configuration
        {
            RPID = origin.Host, RPName = "Expense Tracker", Origins = new HashSet<string> { configured }
        }, null!);
    }
}

public sealed record PasskeyRequest(Guid Id, JsonNode PublicKey);

/// <summary>
/// Registration and sign-in ceremonies. User verification is always required, so a passkey stands for two
/// factors: the device, and the fingerprint, face or PIN that unlocks it.
/// </summary>
public sealed class PasskeyService(AppDbContext db, PasskeyRelyingParty party, TimeProvider clock, ILogger<PasskeyService> logger)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private Fido2 Library => party.Library ?? throw new InvalidOperationException("Passkeys are not configured.");
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public bool Available => party.Library is not null;

    public async Task<PasskeyRequest> BeginRegistrationAsync(User user, CancellationToken ct)
    {
        var known = await db.Passkeys.AsNoTracking().Where(p => p.UserId == user.Id).Select(p => p.CredentialId).ToListAsync(ct);
        var options = Library.RequestNewCredential(new RequestNewCredentialParams
        {
            User = new Fido2User { Id = user.Id.ToByteArray(), Name = user.Username, DisplayName = user.Username },
            ExcludeCredentials = known.Select(id => new PublicKeyCredentialDescriptor(id)).ToList(),
            AuthenticatorSelection = new AuthenticatorSelection
            {
                ResidentKey = ResidentKeyRequirement.Required, UserVerification = UserVerificationRequirement.Required
            },
            // The model of the device is not needed, so it is not asked for.
            AttestationPreference = AttestationConveyancePreference.None
        });
        return await SaveAsync(options.ToJson(), user.Id, ct);
    }

    public Task<PasskeyRequest> BeginSignInAsync(CancellationToken ct) => SaveAsync(
        Library.GetAssertionOptions(new GetAssertionOptionsParams { UserVerification = UserVerificationRequirement.Required }).ToJson(), null, ct);

    /// <summary>Returns the verified credential, not saved yet, or null when the answer is not valid.</summary>
    public async Task<Passkey?> FinishRegistrationAsync(Guid challengeId, Guid userId, JsonElement credential, CancellationToken ct)
    {
        if (await TakeAsync(challengeId, userId, ct) is not { } options) return null;
        return await VerifiedAsync(async () =>
        {
            var answer = credential.Deserialize<AuthenticatorAttestationRawResponse>()!;
            var result = await Library.MakeNewCredentialAsync(new MakeNewCredentialParams
            {
                AttestationResponse = answer, OriginalOptions = CredentialCreateOptions.FromJson(options),
                // The unique index decides, together with the insert.
                IsCredentialIdUniqueToUserCallback = (_, _) => Task.FromResult(true)
            }, ct);
            return new Passkey { UserId = userId, CredentialId = result.Id, PublicKey = result.PublicKey, SignatureCounter = result.SignCount, CreatedAt = Now };
        });
    }

    /// <summary>
    /// Returns the passkey that signed the challenge, with its new counter, or null. The caller holds no lock
    /// yet: it locks the account, and the counter is checked again there by the concurrency token.
    /// </summary>
    public async Task<Passkey?> FinishSignInAsync(Guid challengeId, JsonElement credential, CancellationToken ct)
    {
        if (await TakeAsync(challengeId, null, ct) is not { } options) return null;
        AuthenticatorAssertionRawResponse? answer = null;
        try { answer = credential.Deserialize<AuthenticatorAssertionRawResponse>(); }
        catch (Exception ex) when (ex is JsonException or FormatException) { /* Same answer as a wrong signature. */ }
        if (answer?.RawId is not { Length: > 0 } id || answer.Response is null) return null;
        var passkey = await db.Passkeys.Include(p => p.User).SingleOrDefaultAsync(p => p.CredentialId == id, ct);
        if (passkey is null) return null;
        return await VerifiedAsync(async () =>
        {
            var result = await Library.MakeAssertionAsync(new MakeAssertionParams
            {
                AssertionResponse = answer, OriginalOptions = AssertionOptions.FromJson(options),
                StoredPublicKey = passkey.PublicKey, StoredSignatureCounter = (uint)passkey.SignatureCounter,
                IsUserHandleOwnerOfCredentialIdCallback = (owner, _) =>
                    Task.FromResult(owner.UserHandle.AsSpan().SequenceEqual(passkey.UserId.ToByteArray()))
            }, ct);
            passkey.SignatureCounter = result.SignCount;
            passkey.LastUsedAt = Now;
            return passkey;
        });
    }

    private async Task<PasskeyRequest> SaveAsync(string options, Guid? userId, CancellationToken ct)
    {
        var challenge = new PasskeyChallenge { UserId = userId, Options = options, ExpiresAt = Now + Lifetime };
        db.PasskeyChallenges.Add(challenge);
        await db.SaveChangesAsync(ct);
        return new PasskeyRequest(challenge.Id, JsonNode.Parse(options)!);
    }

    // The delete is the proof of single use: of two answers to one challenge only one removes the row.
    private async Task<string?> TakeAsync(Guid id, Guid? userId, CancellationToken ct)
    {
        var challenge = await db.PasskeyChallenges.SingleOrDefaultAsync(c => c.Id == id && c.UserId == userId, ct);
        if (challenge is null) return null;
        db.PasskeyChallenges.Remove(challenge);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.Entry(challenge).State = EntityState.Detached; return null; }
        return challenge.ExpiresAt > Now ? challenge.Options : null;
    }

    // The library parses bytes chosen by the client and reports damage with several exception types.
    private async Task<Passkey?> VerifiedAsync(Func<Task<Passkey>> verify)
    {
        try { return await verify(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogInformation("Rejected passkey response: {Reason}", ex is Fido2VerificationException known ? known.Code : ex.GetType().Name);
            return null;
        }
    }
}
