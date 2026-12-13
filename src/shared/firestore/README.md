# Firestore client

A small library for the APIs that keep documents in the project's one Firestore database. It calls
Firestore's REST API with the Cloud Run service account's token from the metadata server, so there are
no keys to store. It is AOT-compatible, logs nothing itself, and has no endpoints.

The booking API uses all of it. The access API uses its settings, its named HTTP clients and its token source
(`AddFirestore("Access:Firestore")`), and the client to read the booking API's slot documents; its own store of
access requests still makes its REST calls itself.

Changing it changes the image of each API that uses it, so **bump the version of each of them**
(`booking-api` and `access-api`) in the same change; CI's "Check API image versions are unused" otherwise fails.

## Using it

```csharp
// Setup: a missing {section}:ProjectId stops the API from starting. The settings are read when first needed, so a test
// can still change the configuration and replace the HTTP clients after this has run.
builder.Services.AddFirestore("Booking:Firestore");

// Create: never overwrites. A taken id answers AlreadyExists.
var created = await firestore.CreateAsync("things", id,
    FirestoreContent.Fields(fields => fields.Text("title", "Hello")), cancellationToken);

// Read: null when there is none. Read<T> reports a document of the wrong shape as an unusable answer.
var document = await firestore.GetAsync("things", id, cancellationToken);
var title = document?.Read(d => FirestoreFieldReader.Text(d.Fields, "title"));

// Update: only the named fields, and only if the document is still the version that was read.
var update = new FirestoreUpdate(document.UpdateTime, ["title"], FirestoreContent.Fields(f => f.Text("title", "Bye")));
var result = await firestore.UpdateAsync("things", id, update, cancellationToken);   // Written, NotFound or Changed
```

- **Commit.** `CommitAsync` writes several documents at once, all or nothing, each with its own
  precondition (`FirestoreWrite.Create`: must not exist; `Update` and `Delete`: still the version that was read).
  A commit that misses a precondition is `NotApplied` and writes nothing, and Firestore does not say which write
  it was: read the documents again to tell a changed document from a taken id.
  ```csharp
  var result = await firestore.CommitAsync([
      FirestoreWrite.Update("things", id, new FirestoreUpdate(version, ["title"], FirestoreContent.Fields(f => f.Text("title", "Bye")))),
      FirestoreWrite.Create("claims", claimId, FirestoreContent.Fields(f => f.Text("thingId", id))),
      FirestoreWrite.Delete("claims", oldClaimId, oldClaimVersion),
  ], cancellationToken);
  ```
- **Transactions.** To write something only while what you read is still true, begin a transaction, run the
  queries in it and commit the writes as its end: Firestore does not apply the commit (`NotApplied`) when a
  document the queries returned has changed, or a document that matches them has appeared, since. A
  transaction that is not committed is given up with `RollbackAsync`, so that it holds no locks until it times
  out; a commit, applied or not, ends it. Retry with a new transaction after `NotApplied`.
  ```csharp
  var transaction = await firestore.BeginTransactionAsync(cancellationToken);
  var held = await firestore.QueryAsync(query, transaction, cancellationToken);
  var result = await firestore.CommitAsync([FirestoreWrite.Create("claims", claimId, fields)], transaction, cancellationToken);
  ```
- **Settings.** `{section}:ProjectId` is a Google Cloud project id. `{section}:EmulatorHost`
  (`host:port` of a local Firestore emulator, which gets the fixed token `owner`) is accepted in
  Development only.
- **Failures.** A transport failure, a status that is not a precondition's answer, or an unusable body
  is a `FirestoreException` whose `Category` is `network`, `timeout`, `provider-error` or
  `invalid-response`. Nothing from a request or an answer is kept, so the category is safe to log.
- **Preconditions.** `CreateAsync` sends `currentDocument.exists=false`; `UpdateAsync` sends
  `currentDocument.updateTime` and an `updateMask`, so a field the update names but does not write is
  removed. `revision`s in the APIs are Firestore's `updateTime`.
- **Queries.** `FirestoreQuery.StringRange` filters one string field between two values; a range on one
  field needs only the single-field index Firestore creates itself. `StringEquals` filters one string
  field on a value (the same index), and `All` takes every document of a collection. `IdRange` takes the
  documents whose id lies from one value up to, but not including, another (it needs no index and finds a
  document whatever fields it has or lacks, so use it where a document that is damaged must not be skipped).
  `StringInSelecting` takes the documents whose field equals one of several values, in one query (one snapshot,
  so a document that changes from one value to another meanwhile is not missed by both reads), with a field mask: Firestore
  answers with only the named top-level fields (and the document id), so a caller that needs a few fields of a collection
  never receives the rest. An `IN` on one field needs only the single-field index.
- **Writing and reading by hand.** Reflection-based serialization is not available in a Native AOT
  build, so `FirestoreFieldWriter` and `FirestoreFieldReader` wrap and unwrap Firestore's typed values
  (`stringValue`, `timestampValue`, `mapValue`, ...). Never use reflection-based `{@Object}` logging or
  serialization of a document.
- **Tests.** Replace Google with stubs through the named HTTP clients `FirestoreClients.Rest` and
  `FirestoreClients.Metadata`.
