# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0] - 2026-12-22

### Added

- The Google Workspace security group lookup that was part of the auth API, for the auth and access APIs, with
  `AddGoogleGroups()`. The traversal limits, the Security label rule and the fail-closed behaviour are unchanged.
- `IsMemberOfAnyAsync`: whether an address is in any of the given security groups, stopping at the first one.
- `GetStatusAsync`: whether a group is usable, not found, without the Security label, or not readable.
