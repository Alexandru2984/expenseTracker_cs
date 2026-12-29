using System.Buffers.Binary;
using System.Formats.Cbor;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Models;
using ExpenseTracker.Api.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ExpenseTracker.Tests;

[Collection("Api")]
public class PasskeyTests(TestApiFactory factory)
{
    private const string Secret = "passkey-account-secret";
    private const string Recovery = "ABCDE-F1234-56789-ABCDE";

    /// <summary>A device that signs like a real one, and can be told to misbehave.</summary>
    private sealed class Device
    {
        private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        public byte[] Id { get; } = RandomNumberGenerator.GetBytes(32);
        public uint Counter { get; set; }
        public string Origin { get; init; } = TestApiFactory.PasskeyOrigin;
        public bool Verifies { get; init; } = true;
        public byte[]? Owner { get; set; }

        private byte[] ClientData(string type, JsonElement options) => JsonSerializer.SerializeToUtf8Bytes(new
            { type, challenge = options.GetProperty("challenge").GetString(), origin = Origin, crossOrigin = false });

        private byte[] Data(string domain, byte[]? credential = null)
        {
            var header = new byte[37];
            SHA256.HashData(Encoding.UTF8.GetBytes(domain)).CopyTo(header, 0);
            header[32] = (byte)(1 | (Verifies ? 4 : 0) | (credential is null ? 0 : 0x40));
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(33), ++Counter);
            return [.. header, .. credential ?? []];
        }

        public object Register(JsonElement options)
        {
            Owner = WebEncoders.Base64UrlDecode(options.GetProperty("user").GetProperty("id").GetString()!);
            var point = _key.ExportParameters(false).Q;
            var cose = new CborWriter(CborConformanceMode.Ctap2Canonical);
            cose.WriteStartMap(5);
            cose.WriteInt32(1); cose.WriteInt32(2);
            cose.WriteInt32(3); cose.WriteInt32(-7);
            cose.WriteInt32(-1); cose.WriteInt32(1);
            cose.WriteInt32(-2); cose.WriteByteString(point.X!);
            cose.WriteInt32(-3); cose.WriteByteString(point.Y!);
            cose.WriteEndMap();
            var data = Data(options.GetProperty("rp").GetProperty("id").GetString()!, [.. new byte[16], 0, (byte)Id.Length, .. Id, .. cose.Encode()]);
            var attestation = new CborWriter(CborConformanceMode.Ctap2Canonical);
            attestation.WriteStartMap(3);
            attestation.WriteTextString("fmt"); attestation.WriteTextString("none");
            attestation.WriteTextString("attStmt"); attestation.WriteStartMap(0); attestation.WriteEndMap();
            attestation.WriteTextString("authData"); attestation.WriteByteString(data);
            attestation.WriteEndMap();
            return new
            {
                id = Text(Id), rawId = Text(Id), type = "public-key", clientExtensionResults = new { },
                response = new { clientDataJSON = Text(ClientData("webauthn.create", options)), attestationObject = Text(attestation.Encode()), transports = new[] { "internal" } }
            };
        }

        public object Sign(JsonElement options, ECDsa? otherKey = null)
        {
            var data = Data(options.GetProperty("rpId").GetString()!);
            var client = ClientData("webauthn.get", options);
            var signature = (otherKey ?? _key).SignData([.. data, .. SHA256.HashData(client)], HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
            return new
            {
                id = Text(Id), rawId = Text(Id), type = "public-key", clientExtensionResults = new { },
                response = new { clientDataJSON = Text(client), authenticatorData = Text(data), signature = Text(signature), userHandle = Text(Owner!) }
            };
        }

        private static string Text(byte[] value) => WebEncoders.Base64UrlEncode(value);
    }

    private async Task<(HttpClient Client, User User)> Account(bool mfa = false)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User
        {
            Username = "key_" + Guid.NewGuid().ToString("N"), Email = Guid.NewGuid().ToString("N") + "@example.invalid",
            EmailVerified = true, MfaEnabled = mfa, PasswordHash = PasswordRules.Hash(Secret, mfa)
        };
        var session = new RefreshToken { UserId = user.Id, TokenHash = AuthTokenService.Hash(Guid.NewGuid().ToString()), ExpiresAt = DateTime.UtcNow.AddDays(1) };
        db.Users.Add(user); db.RefreshTokens.Add(session);
        if (mfa) db.MfaRecoveryCodes.Add(new MfaRecoveryCode { UserId = user.Id, CodeHash = MfaSecrets.RecoveryHash(user.Id, Recovery) });
        await db.SaveChangesAsync();
        var jwt = scope.ServiceProvider.GetRequiredService<AuthTokenService>().CreateAccessToken(user, session.Id).token;
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Add("Cookie", $"access_token={jwt}; csrf_token=passkey-csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-Token", "passkey-csrf");
        return (client, user);
    }

    private static async Task<(Guid Id, JsonElement Options)> Begin(HttpClient client, string path, object? body = null)
    {
        var response = await client.PostAsJsonAsync(path, body ?? new { });
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (json.GetProperty("id").GetGuid(), json.GetProperty("publicKey"));
    }
    private static Task<(Guid Id, JsonElement Options)> BeginRegistration(HttpClient client, string? code = null) =>
        Begin(client, "/api/account/passkeys/options", new { currentPassword = Secret, code });
    private static async Task<HttpResponseMessage> Register(HttpClient client, Device device, string? name = null, string? code = null)
    {
        var (id, options) = await BeginRegistration(client, code);
        return await client.PostAsJsonAsync("/api/account/passkeys", new { id, name, credential = device.Register(options) });
    }
    private async Task<(HttpClient Browser, HttpResponseMessage Response)> SignIn(Device device, ECDsa? otherKey = null)
    {
        var browser = factory.CreateClient();
        var (id, options) = await Begin(browser, "/api/auth/passkey/options");
        return (browser, await browser.PostAsJsonAsync("/api/auth/passkey", new { id, credential = device.Sign(options, otherKey) }));
    }
    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> read)
    {
        using var scope = factory.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_registered_passkey_signs_in_alone_and_the_password_keeps_working(bool mfa)
    {
        var (client, user) = await Account(mfa);
        var device = new Device();
        (await Register(client, device, "  Telefon  ", mfa ? Recovery : null)).EnsureSuccessStatusCode();
        var listed = (await client.GetFromJsonAsync<JsonElement>("/api/account/passkeys"));
        Assert.True(listed.GetProperty("available").GetBoolean());
        var item = Assert.Single(listed.GetProperty("items").EnumerateArray());
        Assert.Equal("Telefon", item.GetProperty("name").GetString());
        Assert.Equal(["createdAt", "id", "lastUsedAt", "name"], item.EnumerateObject().Select(p => p.Name).Order());

        var (browser, response) = await SignIn(device);
        response.EnsureSuccessStatusCode();
        Assert.Equal(user.Username, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("username").GetString());
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/auth/me")).StatusCode);
        var stored = await Db(db => db.Passkeys.AsNoTracking().SingleAsync(p => p.UserId == user.Id));
        Assert.Equal(device.Counter, (uint)stored.SignatureCounter);
        Assert.NotNull(stored.LastUsedAt);

        // Optional: the usual way in is unchanged.
        using var other = factory.CreateClient();
        var password = await other.PostAsJsonAsync("/api/auth/login", new { username = user.Username, password = Secret });
        Assert.Equal(mfa ? HttpStatusCode.Accepted : HttpStatusCode.OK, password.StatusCode);
        var kinds = await Db(db => db.SecurityEvents.Where(e => e.UserId == user.Id).Select(e => e.Kind).ToListAsync());
        Assert.Contains(SecurityEventKind.PasskeyAdded, kinds);
        Assert.Contains(kinds, k => k is SecurityEventKind.SignIn or SecurityEventKind.NewBrowserSignIn);
    }

    [Fact]
    public async Task Options_ask_for_a_verified_user_and_reveal_nothing_before_sign_in()
    {
        var (client, user) = await Account();
        var device = new Device();
        (await Register(client, device)).EnsureSuccessStatusCode();
        var (_, registration) = await BeginRegistration(client);
        Assert.Equal(new Uri(TestApiFactory.PasskeyOrigin).Host, registration.GetProperty("rp").GetProperty("id").GetString());
        var selection = registration.GetProperty("authenticatorSelection");
        Assert.Equal("required", selection.GetProperty("userVerification").GetString());
        Assert.Equal("required", selection.GetProperty("residentKey").GetString());
        Assert.Equal("none", registration.GetProperty("attestation").GetString());
        Assert.Equal(WebEncoders.Base64UrlEncode(device.Id), Assert.Single(registration.GetProperty("excludeCredentials").EnumerateArray()).GetProperty("id").GetString());

        using var stranger = factory.CreateClient();
        var response = await stranger.PostAsJsonAsync("/api/auth/passkey/options", new { username = user.Username });
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"userVerification\":\"required\"", text);
        Assert.DoesNotContain(WebEncoders.Base64UrlEncode(device.Id), text);
        Assert.DoesNotContain(user.Username, text);
    }

    [Fact]
    public async Task An_answer_works_once_and_only_for_its_own_challenge()
    {
        var (client, _) = await Account();
        var device = new Device();
        (await Register(client, device)).EnsureSuccessStatusCode();
        using var browser = factory.CreateClient();
        var (id, options) = await Begin(browser, "/api/auth/passkey/options");
        var answer = new { id, credential = device.Sign(options) };
        (await browser.PostAsJsonAsync("/api/auth/passkey", answer)).EnsureSuccessStatusCode();
        using var thief = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await thief.PostAsJsonAsync("/api/auth/passkey", answer)).StatusCode);
        var (fresh, _) = await Begin(thief, "/api/auth/passkey/options");
        Assert.Equal(HttpStatusCode.Unauthorized, (await thief.PostAsJsonAsync("/api/auth/passkey", new { id = fresh, answer.credential })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await thief.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Expired_challenges_are_rejected()
    {
        var (client, user) = await Account();
        var device = new Device();
        (await Register(client, device)).EnsureSuccessStatusCode();
        Task Expire(Guid id) => Db(async db => { (await db.PasskeyChallenges.SingleAsync(c => c.Id == id)).ExpiresAt = DateTime.UtcNow.AddSeconds(-1); return await db.SaveChangesAsync(); });
        var (id, options) = await Begin(client, "/api/auth/passkey/options");
        await Expire(id);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/passkey", new { id, credential = device.Sign(options) })).StatusCode);
        var (second, registration) = await BeginRegistration(client);
        await Expire(second);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/account/passkeys", new { id = second, credential = new Device().Register(registration) })).StatusCode);
        Assert.Equal(1, await Db(db => db.Passkeys.CountAsync(p => p.UserId == user.Id)));
    }

    [Fact]
    public async Task Answers_from_another_site_or_without_user_verification_are_rejected()
    {
        var (client, user) = await Account();
        foreach (var device in new[] { new Device { Origin = "https://expenses.example.evil" }, new Device { Verifies = false } })
            Assert.Equal(HttpStatusCode.BadRequest, (await Register(client, device)).StatusCode);
        Assert.Equal(0, await Db(db => db.Passkeys.CountAsync(p => p.UserId == user.Id)));
    }

    [Fact]
    public async Task Another_key_a_cloned_counter_and_a_foreign_owner_are_rejected()
    {
        var (client, user) = await Account();
        var device = new Device();
        (await Register(client, device)).EnsureSuccessStatusCode();
        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(device, otherKey)).Response.StatusCode);
        device.Counter = 40;
        (await SignIn(device)).Response.EnsureSuccessStatusCode();
        device.Counter = 5; // An older copy of the same key.
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(device)).Response.StatusCode);
        device.Counter = 100;
        var owner = device.Owner;
        device.Owner = Guid.NewGuid().ToByteArray();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(device)).Response.StatusCode);
        device.Owner = owner;
        (await SignIn(device)).Response.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(new Device { Owner = user.Id.ToByteArray() })).Response.StatusCode);
    }

    [Fact]
    public async Task Damaged_answers_are_refused_without_a_server_error()
    {
        var (client, _) = await Account();
        var device = new Device();
        (await Register(client, device)).EnsureSuccessStatusCode();
        string[] damaged = ["{}", "[]", "\"text\"", "17", """{"id":"AA","rawId":"AA","type":"public-key"}""", """{"id":"AA","rawId":"%%","type":"public-key","response":{}}""",
            """{"id":"AA","rawId":"AA","type":"public-key","response":{"clientDataJSON":"AA","authenticatorData":"AA","signature":"AA","attestationObject":"AA"}}"""];
        foreach (var text in damaged)
        {
            var (id, _) = await Begin(client, "/api/auth/passkey/options");
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/passkey", new { id, credential = JsonNode.Parse(text) })).StatusCode);
            var (second, _) = await BeginRegistration(client);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/account/passkeys", new { id = second, credential = JsonNode.Parse(text) })).StatusCode);
        }
        // Real credential, damaged signature parts.
        foreach (var field in new[] { "clientDataJSON", "authenticatorData", "signature" })
        {
            var (id, options) = await Begin(client, "/api/auth/passkey/options");
            var credential = JsonSerializer.SerializeToNode(device.Sign(options))!;
            credential["response"]![field] = "AAAA";
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/passkey", new { id, credential })).StatusCode);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/passkey", new { })).StatusCode);
    }

    [Fact]
    public async Task A_registration_belongs_to_the_account_that_started_it()
    {
        var (victim, _) = await Account();
        var (attacker, attackerUser) = await Account();
        var (id, options) = await BeginRegistration(victim);
        var credential = new Device().Register(options);
        Assert.Equal(HttpStatusCode.BadRequest, (await attacker.PostAsJsonAsync("/api/account/passkeys", new { id, credential })).StatusCode);
        // The refused attempt did not use up the owner's challenge.
        (await victim.PostAsJsonAsync("/api/account/passkeys", new { id, credential })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await victim.PostAsJsonAsync("/api/auth/passkey", new { credential })).StatusCode);
        Assert.Equal(0, await Db(db => db.Passkeys.CountAsync(p => p.UserId == attackerUser.Id)));
    }

    [Fact]
    public async Task One_credential_belongs_to_one_account_and_an_account_has_a_limit()
    {
        var (first, _) = await Account();
        var (second, user) = await Account();
        var device = new Device();
        (await Register(first, device)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await Register(second, device)).StatusCode);
        for (var i = 0; i < Passkey.MaximumPerAccount; i++) (await Register(second, new Device())).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await second.PostAsJsonAsync("/api/account/passkeys/options", new { currentPassword = Secret })).StatusCode);
        Assert.Equal(Passkey.MaximumPerAccount, await Db(db => db.Passkeys.CountAsync(p => p.UserId == user.Id)));
    }

    [Fact]
    public async Task Only_the_owner_removes_a_passkey_and_a_removed_one_stops_working()
    {
        var (client, user) = await Account();
        var (stranger, _) = await Account();
        var device = new Device();
        var id = (await (await Register(client, device)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.DeleteAsync($"/api/account/passkeys/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/account/passkeys/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(device)).Response.StatusCode);
        Assert.Contains(SecurityEventKind.PasskeyRemoved, await Db(db => db.SecurityEvents.Where(e => e.UserId == user.Id).Select(e => e.Kind).ToListAsync()));
    }

    [Fact]
    public async Task A_password_reset_revokes_passkeys_and_the_calendar_link_but_a_password_change_does_not()
    {
        var (client, user) = await Account();
        var device = new Device();
        (await Register(client, device)).EnsureSuccessStatusCode();
        var created = await client.PostAsJsonAsync("/api/account/calendar-feed", new { currentPassword = Secret });
        var link = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("path").GetString();
        const string changed = "second-passkey-secret";
        (await client.PostAsJsonAsync("/api/account/change-password", new { currentPassword = Secret, newPassword = changed })).EnsureSuccessStatusCode();
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync(link)).StatusCode);
        (await SignIn(device)).Response.EnsureSuccessStatusCode();

        const string code = "ABCDE12345";
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.Users.SingleAsync(u => u.Id == user.Id);
            db.VerificationCodes.Add(new VerificationCode
            {
                UserId = user.Id, Purpose = VerificationPurpose.PasswordReset, ExpiresAt = DateTime.UtcNow.AddMinutes(5),
                CodeHash = scope.ServiceProvider.GetRequiredService<AuthTokenService>().HashVerificationCode(account, VerificationPurpose.PasswordReset, code)
            });
            db.PasskeyChallenges.Add(new PasskeyChallenge { UserId = user.Id, Options = "{}", ExpiresAt = DateTime.UtcNow.AddMinutes(5) });
            await db.SaveChangesAsync();
        }
        (await anonymous.PostAsJsonAsync("/api/auth/reset-password", new { email = user.Email, code, newPassword = "third-passkey-secret" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(device)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(link)).StatusCode);
        Assert.False(await Db(db => db.PasskeyChallenges.AnyAsync(c => c.UserId == user.Id)));
    }

    [Fact]
    public async Task A_registration_that_waits_for_a_reset_adds_nothing()
    {
        var (client, user) = await Account();
        var (id, options) = await BeginRegistration(client);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var reset = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM \"Users\" WHERE \"Id\" = {user.Id} FOR UPDATE");
        var registration = client.PostAsJsonAsync("/api/account/passkeys", new { id, credential = new Device().Register(options) });
        await Task.Delay(500);
        Assert.False(registration.IsCompleted);
        await db.PasskeyChallenges.Where(c => c.UserId == user.Id).ExecuteDeleteAsync();
        await reset.CommitAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await registration).StatusCode);
        Assert.False(await Db(context => context.Passkeys.AnyAsync(p => p.UserId == user.Id)));
    }

    [Theory]
    [InlineData("expenses.example.com")]
    [InlineData("http://expenses.example.com")]
    [InlineData("https://expenses.example.com/")]
    [InlineData("https://expenses.example.com/app")]
    public void A_wrong_address_stops_the_start(string origin) =>
        Assert.Throws<InvalidOperationException>(() => new PasskeyRelyingParty(Settings(origin)));

    [Fact]
    public void Without_an_address_the_feature_is_off()
    {
        Assert.Null(new PasskeyRelyingParty(Settings(null)).Library);
        Assert.NotNull(new PasskeyRelyingParty(Settings("http://localhost:5173")).Library);
        Assert.NotNull(new PasskeyRelyingParty(Settings("https://expenses.example.com")).Library);
    }
    private static IConfiguration Settings(string? origin) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Passkeys:Origin"] = origin }).Build();
}
