@ui @login @feature:login @owner:qa
Feature: Demo shop login
  Sign-in and sign-out on the public practice shop.
  Screenshots follow Evidence__Screenshot in config (Always = every step, so the report shows the whole flow).

  Background:
    Given I am on the demo shop login page

  @smoke @priority:P1
  Scenario: Log in with valid credentials
    When I log in to the demo shop as the "standard" user
    Then I should see the products page

  @smoke @priority:P1
  Scenario: Log out returns to the login page
    When I log in to the demo shop as the "standard" user
    Then I should see the products page
    When I log out of the demo shop
    Then I should be back on the demo shop login page

  @regression @priority:P2
  Scenario: Locked out user is refused
    When I log in to the demo shop as the "locked" user
    Then I should see the login error "Sorry, this user has been locked out."

  @regression @priority:P2
  Scenario: Wrong password is refused
    When I log in to the demo shop with username "standard_user" and password "not-the-password"
    Then I should see the login error "Username and password do not match any user in this service"
