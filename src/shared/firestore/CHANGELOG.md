# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.1] - 2026-12-20

### Changed

- Removed comments that describe what the code does; kept the ones that explain why.

## [1.0.0] - 2026-12-13

### Added

- `FirestoreQuery.StringInSelecting`: the documents whose string field equals one of several values, in one query, with a field
  mask, so a query answers with only the fields it names (and the document id).

## [0.1.1] - 2026-12-12

### Added

- Transactions: `FirestoreClient.BeginTransactionAsync` (a `FirestoreTransaction`), `QueryAsync(query, transaction, ...)` and
  `CommitAsync(writes, transaction, ...)`, and `RollbackAsync` to give one up. A commit that ends a transaction is
  `NotApplied` when Firestore aborts it because what the transaction read has changed. The commit and query without a
  transaction are unchanged.
- `FirestoreQuery.IdRange`: the documents whose id lies from one value up to, but not including, another. It needs no
  index and selects a document whatever fields it has or lacks.

### Changed

- The access API now uses the library too (its settings, named HTTP clients and token source, and the client to read the
  booking API's slot documents), so changing it changes the images of both APIs.

## [0.1.0] - 2026-12-12

### Added

- `FirestoreQuery.All` (every document of a collection) and `FirestoreQuery.StringEquals` (documents whose string field
  equals a value).
- `FirestoreClient.CommitAsync`: applies several writes in one `documents:commit`, all or nothing. Each write
  (`FirestoreWrite.Create`, `Update` or `Delete`) carries its own precondition: `exists=false` for a create, the
  `updateTime` that was read for an update or a delete. A commit that misses a precondition (400 `FAILED_PRECONDITION`,
  409, or 404 for a document that is gone) is `FirestoreCommitOutcome.NotApplied` and writes nothing; Firestore does not
  say which write it was, so read the documents to find out. Other failures are a `FirestoreException`, as before.
  The same writes can be committed again after a `409` (`ABORTED`): the body is built from bytes that are read again.
  Resource names in the body keep the ids literal (an id that is not one path segment is an `ArgumentException`); only
  the request path is percent-encoded. A create or update answer without an `updateTime` is a `FirestoreException`
  (`invalid-response`) instead of a missing revision.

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
