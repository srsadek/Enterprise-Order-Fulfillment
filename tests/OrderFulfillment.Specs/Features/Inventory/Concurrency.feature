@e2e @inventory
Feature: Concurrent orders

  Scenario: Two customers reserve the same SKU at the same time
    Given I capture the current inventory snapshot for SKU "SKU-FLASH-001" in region "US-EAST"
    When two customers each order one unit of "SKU-FLASH-001" in "US-EAST" concurrently
    Then both orders should reach "INVENTORY_RESERVED"
    And inventory for "SKU-FLASH-001" in "US-EAST" should decrease available by 2 and increase reserved by 2
