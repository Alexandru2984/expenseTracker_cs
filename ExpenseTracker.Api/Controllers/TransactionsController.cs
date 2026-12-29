using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using ExpenseTracker.Api.Data;
using ExpenseTracker.Api.Dtos;
using ExpenseTracker.Api.Infrastructure;
using ExpenseTracker.Api.Models;
using ExpenseTracker.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Api.Controllers;

/// <summary>Expenses and income. Every query is scoped to the signed-in account.</summary>
[ApiController, Authorize, Route("api/transactions")]
public sealed class TransactionsController(AppDbContext db) : ControllerBase
{
    private const int MaxCsvBytes = 5_000_000;
    private Guid UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private ConflictObjectResult Changed() => Conflict(new ProblemDetails
        { Title = "Tranzacția a fost modificată între timp. Reîncarcă lista înainte de a salva." });
    private ConflictObjectResult Full() => Conflict(new ProblemDetails
        { Title = $"Poți păstra maximum {LedgerCapacity.Maximum} de tranzacții. Exportă și șterge din cele vechi." });

    public sealed class Filter
    {
        [RegularExpression(@"^\d{4}-(0[1-9]|1[0-2])$", ErrorMessage = "Luna trebuie să fie în formatul YYYY-MM.")]
        public string? Month { get; set; }
        public LedgerKind? Kind { get; set; }
        [StringLength(100)] public string? Category { get; set; }
        [RegularExpression("^[A-Za-z]{3}$")] public string? Currency { get; set; }
        [StringLength(100)] public string? Search { get; set; }
    }

    private IQueryable<LedgerEntry> Query(Filter filter)
    {
        var userId = UserId;
        var query = db.Ledger.AsNoTracking().Where(e => e.UserId == userId);
        if (filter.Month is not null && DateOnly.TryParseExact(filter.Month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
        {
            var last = from.AddDays(DateTime.DaysInMonth(from.Year, from.Month) - 1);
            query = query.Where(e => e.OccurredOn >= from && e.OccurredOn <= last);
        }
        if (filter.Kind is { } kind) query = query.Where(e => e.Kind == kind);
        if (!string.IsNullOrWhiteSpace(filter.Category))
        {
            var key = CategoryKey.OrUncategorized(filter.Category);
            query = query.Where(e => e.CategoryKey == key);
        }
        if (filter.Currency is not null)
        {
            var currency = filter.Currency.ToUpperInvariant();
            query = query.Where(e => e.Currency == currency);
        }
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim().ToLowerInvariant();
            query = query.Where(e => e.Title.ToLower().Contains(term) || e.Category.ToLower().Contains(term) || e.Note.ToLower().Contains(term));
        }
        return query;
    }

    private static LedgerEntryResponse ToDto(LedgerEntry e) => new(e.Id, e.Kind, e.Title, e.Amount, e.Currency, e.Category,
        e.OccurredOn, e.Note, e.SubscriptionId, e.Version, e.CreatedAt);

    private static void Apply(LedgerEntryDto dto, LedgerEntry entry)
    {
        entry.Kind = dto.Kind!.Value;
        entry.Title = dto.Title.Trim();
        entry.Amount = dto.Amount;
        entry.Currency = dto.Currency.ToUpperInvariant();
        entry.Category = dto.Category?.Trim() ?? "";
        entry.CategoryKey = CategoryKey.OrUncategorized(dto.Category);
        entry.OccurredOn = dto.OccurredOn!.Value;
        entry.Note = (dto.Note ?? "").Trim().Replace("\r\n", "\n").Replace('\r', '\n');
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] Filter filter, [FromQuery, Range(0, 1_000_000)] int skip = 0,
        [FromQuery, Range(1, 100)] int take = 50, CancellationToken ct = default)
    {
        var query = Query(filter);
        var totals = await query.GroupBy(e => new { e.Currency, e.Kind })
            .Select(g => new LedgerTotal(g.Key.Currency, g.Key.Kind, g.Sum(e => e.Amount), g.Count())).ToListAsync(ct);
        var items = await query.OrderByDescending(e => e.OccurredOn).ThenByDescending(e => e.CreatedAt).ThenBy(e => e.Id)
            .Skip(skip).Take(take).ToListAsync(ct);
        return Ok(new LedgerPage(items.Select(ToDto).ToList(), totals.Sum(t => t.Count),
            totals.OrderBy(t => t.Currency).ThenBy(t => t.Kind).ToList()));
    }

    /// <summary>Categories in use, most frequent first, for suggestions while typing.</summary>
    [HttpGet("categories")]
    public async Task<IActionResult> Categories(CancellationToken ct)
    {
        var userId = UserId;
        return Ok(await db.Ledger.AsNoTracking().Where(e => e.UserId == userId && e.Category != "")
            .GroupBy(e => new { e.CategoryKey, e.Kind })
            .Select(g => new { category = g.Max(e => e.Category)!, kind = g.Key.Kind, count = g.Count() })
            .OrderByDescending(g => g.count).Take(100).ToListAsync(ct));
    }

    [HttpPost, EnableRateLimiting("writes")]
    public async Task<IActionResult> Create(CreateLedgerEntryDto dto, CancellationToken ct)
    {
        if (dto.Id == Guid.Empty) return BadRequest(new ProblemDetails { Title = "Identitatea tranzacției este invalidă." });
        var userId = UserId;
        var id = dto.Id!.Value;
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        await SubscriptionCapacity.LockAsync(db, userId);
        var entry = new LedgerEntry { Id = id, UserId = userId };
        Apply(dto, entry);
        // A retry after a lost response finds its own entry; the same key with other content is a bug in the client.
        if (await db.Ledger.AsNoTracking().SingleOrDefaultAsync(e => e.UserId == userId && e.Id == id, ct) is { } saved)
            return Same(saved, entry) ? Ok(ToDto(saved)) : Conflict(new ProblemDetails { Title = "Această tranzacție a fost deja salvată cu alte date." });
        if (await LedgerCapacity.RemainingAsync(db, userId, ct) == 0) return Full();
        db.Ledger.Add(entry);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return StatusCode(201, ToDto(entry));
    }

    private static bool Same(LedgerEntry a, LedgerEntry b) => a.Kind == b.Kind && a.Title == b.Title && a.Amount == b.Amount
        && a.Currency == b.Currency && a.Category == b.Category && a.OccurredOn == b.OccurredOn && a.Note == b.Note;

    [HttpPut("{id:guid}"), EnableRateLimiting("writes")]
    public async Task<IActionResult> Update(Guid id, UpdateLedgerEntryDto dto, CancellationToken ct)
    {
        var userId = UserId;
        var entry = await db.Ledger.SingleOrDefaultAsync(e => e.UserId == userId && e.Id == id, ct);
        if (entry is null) return NotFound();
        if (entry.Version != dto.Version) return Changed();
        Apply(dto, entry);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        return Ok(ToDto(entry));
    }

    [HttpDelete("{id:guid}"), EnableRateLimiting("writes")]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] Guid? version, CancellationToken ct)
    {
        if (version is null) return BadRequest(new ProblemDetails { Title = "Versiunea tranzacției este obligatorie." });
        var userId = UserId;
        var entry = await db.Ledger.SingleOrDefaultAsync(e => e.UserId == userId && e.Id == id, ct);
        if (entry is null) return NotFound();
        if (entry.Version != version) return Changed();
        db.Ledger.Remove(entry);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        return NoContent();
    }

    /// <summary>
    /// Adds up to 1000 rows that the browser read from a CSV file. Rows that are already in the account are
    /// skipped, but two equal rows in one file are two real payments, so occurrences are counted.
    /// </summary>
    [HttpPost("import"), EnableRateLimiting("writes")]
    public async Task<IActionResult> Import(ImportLedgerDto dto, CancellationToken ct)
    {
        var userId = UserId;
        var proposed = dto.Items.Select(item => { var entry = new LedgerEntry { Id = Guid.NewGuid(), UserId = userId }; Apply(item, entry); return entry; }).ToList();
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        await SubscriptionCapacity.LockAsync(db, userId);
        var from = proposed.Min(e => e.OccurredOn);
        var until = proposed.Max(e => e.OccurredOn);
        var known = (await db.Ledger.AsNoTracking().Where(e => e.UserId == userId && e.OccurredOn >= from && e.OccurredOn <= until)
            .Select(e => new { e.Kind, e.Title, e.Amount, e.Currency, e.OccurredOn }).ToListAsync(ct))
            .GroupBy(e => (e.Kind, Title: e.Title.ToUpperInvariant(), e.Amount, e.Currency, e.OccurredOn))
            .ToDictionary(g => g.Key, g => g.Count());
        var added = new List<LedgerEntry>();
        var skipped = 0;
        foreach (var entry in proposed)
        {
            var key = (entry.Kind, Title: entry.Title.ToUpperInvariant(), entry.Amount, entry.Currency, entry.OccurredOn);
            if (known.TryGetValue(key, out var count) && count > 0) { known[key] = count - 1; skipped++; }
            else added.Add(entry);
        }
        if (added.Count > await LedgerCapacity.RemainingAsync(db, userId, ct)) return Full();
        db.Ledger.AddRange(added);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Ok(new { imported = added.Count, skipped });
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] Filter filter, CancellationToken ct)
    {
        var csv = new StringBuilder("Date,Kind,Title,Amount,Currency,Category,Note\r\n");
        await foreach (var e in Query(filter).OrderBy(e => e.OccurredOn).ThenBy(e => e.CreatedAt).ThenBy(e => e.Id).AsAsyncEnumerable().WithCancellation(ct))
        {
            csv.Append(string.Join(',', e.OccurredOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), e.Kind, Csv.Field(e.Title),
                e.Amount.ToString("0.00", CultureInfo.InvariantCulture), e.Currency, Csv.Field(e.Category), Csv.Field(e.Note))).Append("\r\n");
            if (csv.Length > MaxCsvBytes) return StatusCode(413, new ProblemDetails { Title = "Exportul depășește 5 MB. Alege o singură lună." });
        }
        // The BOM makes Excel read the accented characters correctly.
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv",
            $"tranzactii_{filter.Month ?? "toate"}.csv");
    }
}
