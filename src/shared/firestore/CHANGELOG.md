# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.0.2] - 2026-12-12

### Changed

- Documentation only: the access API now uses the library too (its settings, named HTTP clients and token source, and the
  client to read the booking API's slot documents), so changing it changes the images of both APIs.

## [0.0.1] - 2026-12-12

### Added

- `FirestoreClient`: get a document, run a query, create a document with `currentDocument.exists=false`, and update named
  fields with a `currentDocument.updateTime` precondition, all through Firestore's REST API with the Cloud Run service
  account's token (the token source and its cache come from `Scpp.Shared.Api.Hosting`). A query answer with an error entry
  (also after valid rows) is a provider error, and an entry that is not an object an unusable answer, so a partial answer
  is never returned as if it were all.
- `FirestoreSettings`, read from `{section}:ProjectId` and, in Development only, `{section}:EmulatorHost`.
- `AddFirestore`, which registers the settings (a missing project id stops the host from starting), the named HTTP clients
  and the client.
- `FirestoreContent`, `FirestoreFieldWriter` and `FirestoreFieldReader` to write and read documents by hand, and
  `FirestoreQuery.StringRange`, all Native AOT safe.
