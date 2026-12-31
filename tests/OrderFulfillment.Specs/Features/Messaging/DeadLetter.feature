@e2e @messaging
Feature: Messaging - dead letter

  Scenario: Poison pill message is quarantined to orders-dlq without blocking valid orders
    When I publish a malformed JSON payload to "orders-submitted" with a unique correlationId
    And I submit an order via POST /api/orders for customer "CUST-AFTER-POISON" with 1 unit of "SKU-FLASH-003" at 100.00 in "US-CENTRAL"
    Then an OrderRejectedEvent for that correlationId should appear on the DLQ audit subscription
    And Spanner should contain 0 Orders rows for the poison correlationId
    And polling GET /api/orders should eventually reach status "INVENTORY_RESERVED"
