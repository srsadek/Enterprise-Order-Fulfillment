using Grpc.Core;
using Microsoft.AspNetCore.Mvc;
using OrderIngest.Api.Repositories;
using OrderIngest.Api.Responses;
using OrderIngest.Api.Services;
using Shared.Contracts.Events;
using Shared.Contracts.Requests;

namespace OrderIngest.Api.Endpoints;

public static class OrderEndpoints
{
    /// <summary>Registers the routes for submitting, looking up and cancelling orders.</summary>
    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/orders", HandleCreateOrderAsync)
           .WithName("CreateOrder");

        app.MapGet("/api/orders/{orderId}", HandleGetOrderByIdAsync)
           .WithName("GetOrderById");

        app.MapPost("/api/orders/{orderId}/cancel", HandleCancelOrderAsync)
           .WithName("CancelOrder");

        return app;
    }

    private static async Task<IResult> HandleCreateOrderAsync([FromBody] CreateOrderRequest request, HttpContext httpContext,
        OrderEnrichmentService enrichmentService, PubSubOrderPublisher publisher, IdempotencyRepository idempotencyRepository,
        ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger("OrderEndpoints");

        var correlationId = httpContext.Request.Headers["X-Correlation-ID"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            correlationId = Guid.NewGuid().ToString("N");
        }

        var (isValid, errorMessage) = enrichmentService.Validate(request);
        if (!isValid)
        {
            logger.LogWarning("Order validation failed [CorrelationId: {CorrelationId}]: {Error}", correlationId, errorMessage);
            return Results.BadRequest(new { correlationId, error = errorMessage });
        }

        var submittedEvent = enrichmentService.CreateSubmittedEvent(request, correlationId);
        var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault()?.Trim();

        try
        {
            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                var candidate = new IdempotencyRecord(
                    idempotencyKey,
                    submittedEvent.OrderId,
                    correlationId,
                    submittedEvent.TotalAmount);

                var (isDuplicate, resolved) = await idempotencyRepository.TryClaimKeyAndExecuteAsync(
                    idempotencyKey,
                    candidate,
                    () => publisher.PublishOrderSubmittedAsync(submittedEvent, cancellationToken),
                    cancellationToken);

                if (isDuplicate)
                {
                    logger.LogInformation(
                        "Duplicate Idempotency-Key {IdempotencyKey} returned original OrderId {OrderId}",
                        idempotencyKey, resolved.OrderId);

                    httpContext.Response.Headers["X-Correlation-ID"] = resolved.CorrelationId;

                    return Results.Accepted(
                        $"/api/orders/{resolved.OrderId}",
                        new OrderAcceptedResponse(
                            OrderId: resolved.OrderId,
                            CorrelationId: resolved.CorrelationId,
                            Status: "ACCEPTED",
                            TotalAmount: resolved.TotalAmount,
                            Message: "Duplicate request ignored; returning original order."));
                }
            }
            else
            {
                var messageId = await publisher.PublishOrderSubmittedAsync(submittedEvent, cancellationToken);
                logger.LogInformation(
                    "Published OrderSubmittedEvent [OrderId: {OrderId}, CorrelationId: {CorrelationId}, PubSubMessageId: {MessageId}]",
                    submittedEvent.OrderId, correlationId, messageId);
            }
        }
        catch (RpcException ex)
        {
            logger.LogError(
                ex,
                "Failed to publish OrderSubmittedEvent [OrderId: {OrderId}, CorrelationId: {CorrelationId}, GrpcStatus: {StatusCode}]",
                submittedEvent.OrderId, correlationId, ex.StatusCode);

            httpContext.Response.Headers["X-Correlation-ID"] = correlationId;

            return Results.Json(
                new
                {
                    orderId = submittedEvent.OrderId,
                    correlationId,
                    status = "SERVICE_UNAVAILABLE",
                    error = "Order messaging service is temporarily unavailable. Please retry your request shortly."
                },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        httpContext.Response.Headers["X-Correlation-ID"] = correlationId;

        var response = new OrderAcceptedResponse(
            OrderId: submittedEvent.OrderId,
            CorrelationId: correlationId,
            Status: "ACCEPTED",
            TotalAmount: submittedEvent.TotalAmount,
            Message: "Order accepted for asynchronous fulfillment.");

        return Results.Accepted($"/api/orders/{submittedEvent.OrderId}", response);
    }

    private static async Task<IResult> HandleGetOrderByIdAsync(string orderId, OrderQueryRepository repository, CancellationToken cancellationToken)
    {
        var order = await repository.GetOrderByIdAsync(orderId, cancellationToken);
        return order is null
            ? Results.NotFound(new { orderId, message = "Order not found." })
            : Results.Ok(order);
    }

    private static async Task<IResult> HandleCancelOrderAsync(string orderId, HttpContext httpContext, OrderQueryRepository repository,
        PubSubOrderPublisher publisher, ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger("OrderEndpoints");
        var order = await repository.GetOrderByIdAsync(orderId, cancellationToken);

        if (order is null)
            return Results.NotFound(new { orderId, message = "Order not found." });

        var correlationId = httpContext.Request.Headers["X-Correlation-ID"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(correlationId))
            correlationId = order.CorrelationId;

        var cancelledEvent = new OrderCancelledEvent(
            OrderId: order.OrderId,
            CorrelationId: correlationId,
            Reason: "Customer requested cancellation",
            CancelledAtUtc: DateTime.UtcNow);

        try
        {
            await publisher.PublishOrderCancelledAsync(cancelledEvent, cancellationToken);
        }
        catch (RpcException ex)
        {
            logger.LogError(
                ex,
                "Failed to publish OrderCancelledEvent [OrderId: {OrderId}, CorrelationId: {CorrelationId}, GrpcStatus: {StatusCode}]",
                order.OrderId, correlationId, ex.StatusCode);

            return Results.Json(
                new
                {
                    orderId = order.OrderId,
                    correlationId,
                    status = "SERVICE_UNAVAILABLE",
                    error = "Order cancellation messaging service is temporarily unavailable. Please retry shortly."
                },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        httpContext.Response.Headers["X-Correlation-ID"] = correlationId;

        return Results.Accepted(
            $"/api/orders/{order.OrderId}",
            new
            {
                orderId = order.OrderId,
                correlationId,
                status = "CANCELLATION_REQUESTED",
                message = "Order cancellation accepted for asynchronous processing."
            });
    }
}
