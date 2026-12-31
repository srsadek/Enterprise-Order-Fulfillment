@e2e @inventory
Feature: Inventory - reservation

  Scenario: Single-item order reserves stock and updates order status to INVENTORY_RESERVED
    Given I capture the current inventory snapshot for SKU "SKU-FLASH-001" in region "US-EAST"
    When I submit an order via POST /api/orders for customer "CUST-RES-01" with 2 units of "SKU-FLASH-001" at 150.00 in "US-EAST"
    Then the API should respond with HTTP 202 Accepted and an OrderId
    And polling GET /api/orders should eventually reach status "INVENTORY_RESERVED"
    And inventory for "SKU-FLASH-001" in "US-EAST" should decrease available by 2 and increase reserved by 2

  Scenario: Multi-item order reserves all SKUs atomically
    Given I capture the current inventory snapshot for SKU "SKU-FLASH-001" in region "US-EAST"
    And I capture the current inventory snapshot for SKU "SKU-FLASH-003" in region "US-CENTRAL"
    When I submit a multi-item order with 1 unit of "SKU-FLASH-001" in "US-EAST" and 2 units of "SKU-FLASH-003" in "US-CENTRAL"
    Then the API should respond with HTTP 202 Accepted and an OrderId
    And polling GET /api/orders should eventually reach status "INVENTORY_RESERVED"
    And inventory for "SKU-FLASH-001" in "US-EAST" should decrease available by 1 and increase reserved by 1
    And inventory for "SKU-FLASH-003" in "US-CENTRAL" should decrease available by 2 and increase reserved by 2

  Scenario: All-or-nothing partial shortage rolls back entire order to BACKORDERED
    Given I capture the current inventory snapshot for SKU "SKU-FLASH-001" in region "US-EAST"
    And I capture the current inventory snapshot for SKU "SKU-FLASH-002" in region "US-WEST"
    When I submit a multi-item order with 1 unit of "SKU-FLASH-001" in "US-EAST" and 999 units of "SKU-FLASH-002" in "US-WEST"
    Then the API should respond with HTTP 202 Accepted and an OrderId
    And polling GET /api/orders should eventually reach status "BACKORDERED"
    And the order should record a "FAILED_INSUFFICIENT_STOCK" reservation for "SKU-FLASH-002"
    And inventory for "SKU-FLASH-001" in "US-EAST" should remain unchanged
    And inventory for "SKU-FLASH-002" in "US-WEST" should remain unchanged

  Scenario: Warehouse region mismatch marks order BACKORDERED without touching other regions
    Given I capture the current inventory snapshot for SKU "SKU-FLASH-001" in region "US-EAST"
    When I submit an order via POST /api/orders for customer "CUST-REG-MISMATCH" with 1 unit of "SKU-FLASH-001" at 150.00 in "EU-CENTRAL"
    Then the API should respond with HTTP 202 Accepted and an OrderId
    And polling GET /api/orders should eventually reach status "BACKORDERED"
    And the order should record a "FAILED_INSUFFICIENT_STOCK" reservation for "SKU-FLASH-001"
    And inventory for "SKU-FLASH-001" in "US-EAST" should remain unchanged

  Scenario: Unknown SKU safely transitions order to BACKORDERED without crashing worker
    When I submit an order via POST /api/orders for customer "CUST-UNKNOWN-SKU" with 1 unit of "SKU-NONEXISTENT-999" at 99.00 in "US-EAST"
    Then the API should respond with HTTP 202 Accepted and an OrderId
    And polling GET /api/orders should eventually reach status "BACKORDERED"
    And the order should record a "FAILED_INSUFFICIENT_STOCK" reservation for "SKU-NONEXISTENT-999"
