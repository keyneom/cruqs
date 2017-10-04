### What is this repository for? ###

* A framework for a generic command-side pipeline meant to allow you to focus on the business logic and forget about the other CRUD. 

### How do I get set up? ###

* Uses dotnet core 2

### Contribution guidelines ###

* To come
* Things that would be cool though are:
- An attribute that identifies a property as being associated with a certain fact (e.g. the `Deleted` property should produce a `Deleted<TFlatModel>` fact, even if it came through as part of an update command)
- Facts are returned from the Aggregate and then processed in bulk
- etc.