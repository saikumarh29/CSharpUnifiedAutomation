@desktop @nonparallel @feature:calculator @owner:qa
Feature: Desktop app sample - Windows Calculator
  Drives a Windows desktop app through Appium (NovaWindows driver), with the same
  page-object style, screenshots, retry, report and ADO handling as the web tests.
  Runs one scenario at a time (nonparallel tag): there is only one desktop.

  Background:
    Given the calculator is open

  @smoke @priority:P2
  Scenario: Add two numbers
    When I calculate 7 + 8
    Then the calculator should show "15"

  @regression @priority:P3
  Scenario Outline: Basic operations - <left> <op> <right>
    When I calculate <left> <op> <right>
    Then the calculator should show "<result>"

    Examples:
      | left | op | right | result |
      | 9    | *  | 6     | 54     |
      | 20   | -  | 5     | 15     |
      | 56   | /  | 8     | 7      |

  @regression @priority:P3
  Scenario: Clear resets the display
    When I enter the number 123
    And I clear the calculator
    Then the calculator should show "0"
