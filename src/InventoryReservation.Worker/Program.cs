using Google.Api.Gax;
using Google.Cloud.PubSub.V1;
using InventoryReservation.Worker.Repositories;
using InventoryReservation.Worker.Services;
using InventoryReservation.Worker.Workers;
using Shared.Contracts.Constants;
using Shared.Data;

var builder = Host.CreateApplicationBuilder(args);

var projectId = Environment.GetEnvironmentVariable("GCP_PROJECT_ID") ?? GcpTopology.DefaultProjectId;

builder.Services.AddSpannerExecutor(GcpTopology.GetSpannerConnectionString(projectId));
builder.Services.AddSingleton<SpannerInventoryRepository>();
builder.Services.AddSingleton<InventoryReservationHandler>();
builder.Services.AddSingleton<InventoryCancellationHandler>();

builder.Services.AddHostedService(sp =>
{
    var confirmedSubscriber = new SubscriberClientBuilder
    {
        SubscriptionName = SubscriptionName.FromProjectSubscription(projectId, GcpTopology.OrdersConfirmedInventorySub),
        EmulatorDetection = EmulatorDetection.EmulatorOnly
    }.Build();

    return new InventorySubscriptionWorker(
        confirmedSubscriber,
        sp.GetRequiredService<InventoryReservationHandler>(),
        sp.GetRequiredService<ILogger<InventorySubscriptionWorker>>());
});

builder.Services.AddHostedService(sp =>
{
    var cancelledSubscriber = new SubscriberClientBuilder
    {
        SubscriptionName = SubscriptionName.FromProjectSubscription(projectId, GcpTopology.OrdersCancelledInventorySub),
        EmulatorDetection = EmulatorDetection.EmulatorOnly
    }.Build();

    return new InventoryCancellationWorker(
        cancelledSubscriber,
        sp.GetRequiredService<InventoryCancellationHandler>(),
        sp.GetRequiredService<ILogger<InventoryCancellationWorker>>());
});

var host = builder.Build();
await host.RunAsync();
