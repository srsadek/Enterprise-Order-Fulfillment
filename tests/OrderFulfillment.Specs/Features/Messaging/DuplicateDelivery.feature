@e2e @messaging
Feature: Messaging - duplicate delivery

  Scenario: Duplicate OrderSubmittedEvent delivery does not double-deduct stock
    Given I capture the current inventory snapshot for SKU "SKU-FLASH-003" in region "US-CENTRAL"
    When I publish the exact same OrderSubmittedEvent twice to "orders-submitted" for 3 units of "SKU-FLASH-003" at 100.00 in "US-CENTRAL"
    Then polling GET /api/orders should eventually reach status "INVENTORY_RESERVED"
    And Spanner should contain 1 order for that correlationId
    And the order should have one reservation
    And inventory for "SKU-FLASH-003" in "US-CENTRAL" should decrease available by 3 and increase reserved by 3
