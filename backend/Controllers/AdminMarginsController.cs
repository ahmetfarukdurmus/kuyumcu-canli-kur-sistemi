using KuyumcuKur.Api.Data;
using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Models;
using KuyumcuKur.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KuyumcuKur.Api.Controllers;

[ApiController]
[Route("api/admin/margins")]
public sealed class AdminMarginsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly RateCacheService _cacheService;

    public AdminMarginsController(AppDbContext db, RateCacheService cacheService)
    {
        _db = db;
        _cacheService = cacheService;
    }

    [HttpGet]
    public async Task<ActionResult<List<MarginRuleItemDto>>> GetAllMargins(CancellationToken cancellationToken)
    {
        var items = await _db.MarketItems
            .AsNoTracking()
            .Include(m => m.MarginRule)
            .Include(m => m.CurrentRate)
            .Where(m => m.IsActive)
            .OrderBy(m => m.SortOrder)
            .ToListAsync(cancellationToken);

        var result = items.Select(m => new MarginRuleItemDto
        {
            ItemId = m.Id,
            Code = m.Code,
            Name = m.Name,
            Category = m.Category,
            DecimalPlaces = m.DecimalPlaces,
            IsVitrin = m.IsVitrin,
            SortOrder = m.SortOrder,
            MarginType = m.MarginRule?.MarginType ?? "FIXED",
            BuyMargin = m.MarginRule?.BuyMargin ?? 0m,
            SellMargin = m.MarginRule?.SellMargin ?? 0m,
            RoundStep = m.MarginRule?.RoundStep ?? 0.50m,
            RawBuy = m.CurrentRate?.RawBuy ?? 0m,
            RawSell = m.CurrentRate?.RawSell ?? 0m,
            FinalBuy = m.CurrentRate?.FinalBuy ?? 0m,
            FinalSell = m.CurrentRate?.FinalSell ?? 0m
        }).ToList();

        return Ok(result);
    }

    [HttpPut("{itemId:int}")]
    public async Task<ActionResult<LiveRateDto>> UpdateMargin(
        int itemId,
        [FromBody] UpdateMarginRuleRequest request,
        CancellationToken cancellationToken)
    {
        var item = await _db.MarketItems
            .Include(m => m.MarginRule)
            .FirstOrDefaultAsync(m => m.Id == itemId, cancellationToken);

        if (item is null)
            return NotFound(new { message = "Kalem bulunamadı." });

        item.IsVitrin = request.IsVitrin;

        if (item.MarginRule is null)
        {
            item.MarginRule = new MarginRule
            {
                ItemId = item.Id,
                MarginType = request.MarginType.ToUpperInvariant(),
                BuyMargin = request.BuyMargin,
                SellMargin = request.SellMargin,
                RoundStep = request.RoundStep
            };
            _db.MarginRules.Add(item.MarginRule);
        }
        else
        {
            item.MarginRule.MarginType = request.MarginType.ToUpperInvariant();
            item.MarginRule.BuyMargin = request.BuyMargin;
            item.MarginRule.SellMargin = request.SellMargin;
            item.MarginRule.RoundStep = request.RoundStep;
        }

        await _db.SaveChangesAsync(cancellationToken);

        // 3 saniyelik döngüyü beklemeden önbelleği güncelle ve SignalR ile tüm ekranlara bas
        var updatedRates = await _cacheService.RecalculateAndBroadcastForItemsAsync(new[] { itemId }, cancellationToken);
        return Ok(updatedRates.FirstOrDefault());
    }

    [HttpPut("bulk")]
    public async Task<ActionResult<List<LiveRateDto>>> BulkUpdateMargins(
        [FromBody] List<BulkUpdateMarginRuleItem> requests,
        CancellationToken cancellationToken)
    {
        if (requests is null || requests.Count == 0)
            return BadRequest(new { message = "Güncellenecek kayıt bulunamadı." });

        var ids = requests.Select(r => r.ItemId).Distinct().ToList();
        var items = await _db.MarketItems
            .Include(m => m.MarginRule)
            .Where(m => ids.Contains(m.Id))
            .ToListAsync(cancellationToken);

        var itemMap = items.ToDictionary(i => i.Id);
        var updatedIds = new List<int>();

        foreach (var req in requests)
        {
            if (!itemMap.TryGetValue(req.ItemId, out var item)) continue;

            item.IsVitrin = req.IsVitrin;
            if (item.MarginRule is null)
            {
                item.MarginRule = new MarginRule
                {
                    ItemId = item.Id,
                    MarginType = req.MarginType.ToUpperInvariant(),
                    BuyMargin = req.BuyMargin,
                    SellMargin = req.SellMargin,
                    RoundStep = req.RoundStep
                };
                _db.MarginRules.Add(item.MarginRule);
            }
            else
            {
                item.MarginRule.MarginType = req.MarginType.ToUpperInvariant();
                item.MarginRule.BuyMargin = req.BuyMargin;
                item.MarginRule.SellMargin = req.SellMargin;
                item.MarginRule.RoundStep = req.RoundStep;
            }

            updatedIds.Add(item.Id);
        }

        await _db.SaveChangesAsync(cancellationToken);

        var updatedRates = await _cacheService.RecalculateAndBroadcastForItemsAsync(updatedIds, cancellationToken);
        return Ok(updatedRates);
    }
}
