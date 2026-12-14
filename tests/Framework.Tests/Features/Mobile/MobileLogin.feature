@mobile @nonparallel @feature:mobile-login @owner:qa
Feature: Mobile app sample - shop app login
  Drives the sample shop app on Android or iOS through Appium (Appium__MobileProfile).
  Runs when an emulator or phone is connected, otherwise skipped (see apps/README.md).

  Background:
    Given the shop app is open on the login screen

  @smoke @priority:P1
  Scenario: Log in with valid credentials
    When I log in to the shop app as the "standard" user
    Then the shop app should show the products screen

  @smoke @priority:P1
  Scenario: Log out returns to the login screen
    When I log in to the shop app as the "standard" user
    Then the shop app should show the products screen
    When I log out of the shop app
    Then the shop app should show the login screen

  @regression @priority:P2
  Scenario: Locked out user is refused
    When I log in to the shop app as the "locked" user
    Then the shop app should show the login error "Sorry, this user has been locked out."
