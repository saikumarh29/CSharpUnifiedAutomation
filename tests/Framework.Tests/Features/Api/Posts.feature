@api @feature:posts-api @owner:qa
Feature: API sample - posts
  REST tests with RestAssured.Net against a public sample API (Apis__jsonplaceholder).
  No browser is started; every request and response is attached to the report.

  @smoke @priority:P1
  Scenario: Get a single post
    When I get post 1
    Then the response status should be 200
    And the response field "id" should be "1"
    And the response field "title" should not be empty
    And the response should match the "post" schema
    And the response time should be under 10000 ms

  @regression @priority:P2
  Scenario: List the posts of a user
    When I list the posts of user 1
    Then the response status should be 200
    And the response should contain 10 items
    And every item should have "userId" equal to "1"

  @regression @priority:P2
  Scenario: Create a post
    When I create a post titled "Automation framework" with body "Created by the API sample" for user 1
    Then the response status should be 201
    And the response field "title" should be "Automation framework"
    And the response field "userId" should be "1"
    And the response field "id" should not be empty

  @regression @priority:P2
  Scenario: Update the title of a post
    When I change the title of post 1 to "Updated by automation"
    Then the response status should be 200
    And the response field "title" should be "Updated by automation"

  @regression @priority:P3
  Scenario: Delete a post
    When I delete post 1
    Then the response status should be 200

  @regression @priority:P3
  Scenario: Unknown post is not found
    When I get post 99999
    Then the response status should be 404
