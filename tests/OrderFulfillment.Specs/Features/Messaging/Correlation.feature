@e2e @messaging
Feature: Messaging - correlation

  Scenario: Correlation ID propagates end-to-end across Orders and InventoryReservations
    When I submit an order via POST /api/orders for customer "CUST-TRACE-01" with 1 unit of "SKU-FLASH-003" at 100.00 in "US-CENTRAL"
    Then the API should respond with HTTP 202 Accepted and echo X-Correlation-ID
    And polling GET /api/orders should eventually reach status "INVENTORY_RESERVED"
    And the order and its reservation should have the original correlation ID
