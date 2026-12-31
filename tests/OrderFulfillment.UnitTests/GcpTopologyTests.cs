using Shared.Contracts.Constants;

namespace OrderFulfillment.UnitTests;

public sealed class GcpTopologyTests
{
    /// <summary>Checks the default emulator project.</summary>
    [Fact]
    public void GetSpannerConnectionString_UsesDefaultProjectId_WhenOmitted()
    {
        var connectionString = GcpTopology.GetSpannerConnectionString();

        Assert.Equal(
            "Data Source=projects/local-enterprise-project/instances/fulfillment-instance/databases/orders-spanner-db",
            connectionString);
    }

    /// <summary>Checks that an explicit project overrides the default.</summary>
    [Fact]
    public void GetSpannerConnectionString_UsesCustomProjectId_WhenProvided()
    {
        var connectionString = GcpTopology.GetSpannerConnectionString("custom-project");

        Assert.Equal(
            "Data Source=projects/custom-project/instances/fulfillment-instance/databases/orders-spanner-db",
            connectionString);
    }
}
