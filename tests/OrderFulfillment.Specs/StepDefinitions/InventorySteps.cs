using Google.Cloud.Spanner.Data;
using OrderFulfillment.Specs.Database;

namespace OrderFulfillment.Specs.StepDefinitions;

[Binding]
public sealed class InventorySteps(OrderTestContext context, SpannerQueryRunner db)
{
    /// <summary>Saves the available and reserved quantities before the order is submitted.</summary>
    [Given(@"I capture the current inventory snapshot for SKU ""(.*)"" in region ""(.*)""")]
    public async Task GivenICaptureInventorySnapshot(string sku, string region)
    {
        var snapshot = await GetStockSnapshotAsync(sku, region);
        Assert.NotNull(snapshot);

        context.InitialStockSnapshots[OrderTestContext.StockKey(sku, region)] = snapshot;
    }

    /// <summary>Compares the stock change with the quantities expected for this reservation.</summary>
    [Then(@"inventory for ""(.*)"" in ""(.*)"" should decrease available by (\d+) and increase reserved by (\d+)")]
    public async Task ThenInventoryShouldReflectDelta(string sku, string region, long availableDelta, long reservedDelta)
    {
        var initial = context.InitialStockSnapshots[OrderTestContext.StockKey(sku, region)];
        var current = await GetStockSnapshotAsync(sku, region);

        Assert.NotNull(current);
        Assert.Equal(initial.AvailableQuantity - availableDelta, current.AvailableQuantity);
        Assert.Equal(initial.ReservedQuantity + reservedDelta, current.ReservedQuantity);
    }

    /// <summary>Verifies that both stock quantities still match the initial snapshot.</summary>
    [Then(@"inventory for ""(.*)"" in ""(.*)"" should remain unchanged")]
    public async Task ThenInventoryShouldRemainUnchanged(string sku, string region)
    {
        var initial = context.InitialStockSnapshots[OrderTestContext.StockKey(sku, region)];
        var current = await GetStockSnapshotAsync(sku, region);

        Assert.NotNull(current);
        Assert.Equal(initial.AvailableQuantity, current.AvailableQuantity);
        Assert.Equal(initial.ReservedQuantity, current.ReservedQuantity);
    }

    private async Task<StockSnapshot?> GetStockSnapshotAsync(string sku, string region) =>
        (await db.QueryAsync<StockSnapshot>(
            @"SELECT Sku, WarehouseRegion, AvailableQuantity, ReservedQuantity
              FROM InventoryStock WHERE Sku = @sku AND WarehouseRegion = @region",
            new SpannerParameterCollection
            {
                { "sku", SpannerDbType.String, sku },
                { "region", SpannerDbType.String, region }
            })).SingleOrDefault();
}
