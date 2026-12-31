using Google.Api.Gax;
using Google.Cloud.PubSub.V1;
using OrderIngest.Api.Endpoints;
using OrderIngest.Api.Repositories;
using OrderIngest.Api.Services;
using Shared.Contracts.Constants;
using Shared.Data;

var builder = WebApplication.CreateBuilder(args);

var projectId = Environment.GetEnvironmentVariable("GCP_PROJECT_ID") ?? GcpTopology.DefaultProjectId;

builder.Services.AddSingleton(_ =>
{
    var submittedPub = new PublisherClientBuilder
    {
        TopicName = TopicName.FromProjectTopic(projectId, GcpTopology.OrdersSubmittedTopic),
        EmulatorDetection = EmulatorDetection.EmulatorOnly
    }.Build();

    var cancelledPub = new PublisherClientBuilder
    {
        TopicName = TopicName.FromProjectTopic(projectId, GcpTopology.OrdersCancelledTopic),
        EmulatorDetection = EmulatorDetection.EmulatorOnly
    }.Build();

    return new PubSubOrderPublisher(submittedPub, cancelledPub);
});

builder.Services.AddSpannerExecutor(GcpTopology.GetSpannerConnectionString(projectId));
builder.Services.AddSingleton<OrderQueryRepository>();
builder.Services.AddSingleton<IdempotencyRepository>();
builder.Services.AddSingleton<OrderEnrichmentService>();

var app = builder.Build();

app.MapHealthEndpoints();
app.MapOrderEndpoints();
app.MapTestDataEndpoints();

app.Run();
