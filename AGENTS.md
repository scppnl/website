# Executing approved plans

These instructions apply to the lead agent only. They are shared by Codex and
Claude Code; each tool defines its own `executor` subagent:

| Tool        | Executor definition           | Executor model             |
| ----------- | ----------------------------- | -------------------------- |
| Codex       | `.codex/agents/executor.toml` | GPT-6.2 Sol, high effort   |
| Claude Code | `.claude/agents/executor.md`  | Claude Sonnet, high effort |

- In plan mode, include a short execution step in the proposed plan assigning
  implementation, testing and local commits to the `executor` subagent, and
  review and any push to the lead. Wait for acceptance before starting
  implementation.
- When the user accepts the plan, including when accepting also switches to an
  auto or auto-accept mode, immediately spawn `executor` to implement it. Use
  the accepted plan directly. Skip a second proposal, model selection, or
  approval of the same plan.
- Give the executor the agreed scope, relevant paths and interfaces, acceptance
  criteria, and verification steps. Its work stays in the local checkout: it may
  commit, but leave pushes, pull requests and other GitHub writes out of its
  assignment and tell it not to do them. Claude Code's auto mode reviews the
  assignment before the subagent starts and blocks one that pushes to the
  remote, so a push in the hand-off stops the whole plan. If the named
  `executor` is unavailable but model-based delegation is, spawn a subagent on
  the executor model from the table above (Codex: `gpt-6.2-sol` at high
  reasoning effort; Claude Code: `sonnet` at high effort) with that assignment.
- Review the diff and test results against the plan. Send any needed fixes back
  to the executor, verify the result, and report the changes and remaining gaps.
  The lead pushes the reviewed commits itself, to the branch the session
  designates, when the user's request or the session's git instructions call for
  a push. If delegation is unavailable, report the blocker and leave the plan
  ready for execution.

# Git commit identity

Use `Michel Megens <mtm.megens@gmail.com>` for both
the author and committer of every commit in this repository, including review
artifacts. Set this identity in repository-local Git configuration before
committing; do not inherit an email address from the environment's global config.

Before pushing, inspect both author and committer with `git show --format=fuller`.
After pushing, verify that GitHub attributes both identities to `michelmegens`.

# Versions and changelogs

Never merge a change that leaves a project unversioned. Every project a change
touches (`src/apps/*`, `src/foundation/*`, `src/shared/*`) gets a new version in
the same change, and its `CHANGELOG.md` gets a dated heading for it:

- Bump the version where the project declares it: `<Version>` in an API's
  `.csproj`; `version` in `package.json` and the two version fields at the top of
  `package-lock.json` for the sites and the gateway.
- Write the entries under `## [x.y.z] - YYYY-MM-DD`. Do not add or leave a
  `## [Unreleased]` heading.
- Use the next patch version, for example `0.0.3` to `0.0.4`, unless the user
  names another. Releases such as a minor bump are the user's decision.
- An API's container image tag is its csproj version, and CI's "Check API image
  versions are unused" fails while that tag already exists. After merging `main`,
  check that the version you picked is still the next free one.

# .NET projects

Put every type in its own file, including classes, records, structs, interfaces,
enums, and delegates.

# API path design

API hosts already identify the service as an API. Do not include an `/api` or
`/API` segment in endpoint paths or route groups. Use paths such as `/contact`
and `/bookings`, for example `https://api.example.org/bookings`.

Use lowercase, resource-oriented paths with hyphens between words. Use HTTP
methods to express operations, keeping resource names consistent across endpoints.
When changing a path, update backend routes, frontend callers, tests, and
documentation together so they all use the same URL.

# API setup

When setting up an API, configure Serilog through Microsoft.Extensions.Logging
before building the host. Application code must use injected `ILogger<T>` and
structured message templates; keep Serilog-specific APIs in logging setup.

Replace the default logging providers, configure readable console output, and
enrich events with the application name, environment, and logging scope properties.
Use Information by default and Warning for Microsoft.AspNetCore and System.
Add Serilog request completion logging before endpoint execution so each request
records its method, path, status, and duration. Use the host's DI-managed logger
for request logging and preserve the static logger to keep hosts isolated.
Do not add logs of raw request bodies, credentials, or additional contact/booking
payload fields. Preserve the contact API's established normalized submission log
contract.

Follow the existing APIs' explicit code-based sink configuration to preserve
Native AOT compatibility. Let the host dispose and flush the logger. Verify the
Microsoft ILogger integration, request logging, and Native AOT publish/run as part
of API setup; resolve new logging-related trimming and AOT warnings.
Pin Serilog core to 4.4 or later for its trimming support. Use named scalar
properties and collections; reflection-based `{@Object}` destructuring is
disabled in trimmed/native builds.
