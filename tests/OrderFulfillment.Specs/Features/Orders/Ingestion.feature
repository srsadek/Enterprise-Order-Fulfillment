@e2e @orders
Feature: Orders - ingestion

  @validOrder
  Scenario: Valid order submission creates order and items in Spanner
    When I submit an order via POST /api/orders for customer "CUST-INGEST-01" with 1 unit of "SKU-FLASH-001" at 150.00 in "US-EAST"
    Then the API should respond with HTTP 202 Accepted and an OrderId
    And polling GET /api/orders should eventually reach status "INVENTORY_RESERVED"
    And Spanner should contain the order with 1 interleaved line item and total 162.00

  Scenario Outline: Reject an order with <problem>
    When I submit an order with customer ID "<customer>" and quantity <quantity> at <price>
    Then the API should respond with HTTP 400 Bad Request
    And Spanner should contain 0 orders for that correlationId

    Examples:
      | problem             | customer | quantity | price  |
      | missing customer ID |          | 1        | 150.00 |
      | zero quantity       | CUST-01  | 0        | 150.00 |
      | negative price      | CUST-01  | 1        | -1.00  |
