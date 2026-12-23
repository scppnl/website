# Google Workspace security groups

The library with which the auth and access APIs ask Google whether a person is a member of a Workspace group, through
the Cloud Identity Groups API. It is AOT-compatible, logs nothing itself, and has no endpoints.

Changing it changes the images of the APIs that use it, so **bump the version of each of them** (`access-api`,
`auth-api`) in the same change; CI's "Check API image versions are unused" otherwise fails.

## Using it

```csharp
builder.Services.AddGoogleGroups();

// GoogleGroupsClient, injected:
var memberOf = await groups.GetSecurityGroupsAsync(email, configuredGroups, cancellationToken);
var allowed = await groups.IsMemberOfAnyAsync(email, allowedGroups, cancellationToken);
var status = await groups.GetStatusAsync(address, cancellationToken);
```

- **Only security groups count.** Only a group that carries Workspace's **Security** label can contain anyone: adding
  someone to an ordinary mailing list can never grant access. The groups nested in it need no label.
- **The calls** are `groups:lookup` (address to resource name), `groups.get` (the labels) and `memberships.list` (the
  members, following nested groups and paging). They work on every Workspace edition; `searchTransitiveGroups` does not
  and is not used.
- **Fail closed.** A lookup that exceeds 25 groups for one configured group (the group included), reads more than 10
  pages of members in any group, or meets nesting more than 5 levels deep fails, as does a refused or unreadable call:
  `GoogleGroupsException`, which holds only the category, the call, the status code and Google's error word. An answer
  that cannot be trusted is never read as "not a member".
- **Status.** `GetStatusAsync` answers `Usable`, `NotFound`, `NoSecurityLabel` or `NotReadable`. `NotReadable` is Google
  answering `403` to the lookup or the get, which it does both for a missing role and for a group outside the
  organization (sometimes also for an unknown one). Other failures throw.
- **The token** is that of the API's own service account, from the metadata server, with the scope
  `https://www.googleapis.com/auth/cloud-identity.groups.readonly`, so there is no key to store. The token source is a
  type of its own: `AddFirestore` registers the metadata token source of `api-hosting` with another scope.

The service account needs the Workspace **Groups Reader** admin role; see the
[auth API guide](../../foundation/auth-api/README.md#permissions).

Tests replace the transport: `services.AddHttpClient(GoogleGroupsClients.Cloud)` with
`.ConfigurePrimaryHttpMessageHandler(...)`. The client serves both the metadata server and Cloud Identity.

```sh
npm run nx -- run google-groups:test
```
