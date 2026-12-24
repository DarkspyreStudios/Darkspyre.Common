# Darkspyre.Common

Shared libraries for Darkspyre applications. Each library is its own project and DLL under `src/`, with its tests under
`tests/`.

The Darkspyre Harness rules are in agent-ds `AGENTS.md`. This file adds only what is particular to this repository.

## Design record

The design record (common law L8) is `README.md`: one section per library, with what it does, its seams and how a
consumer starts it. A change to a library's pattern, seam, interface or data shape updates its section in the same
commit.

## Public contracts

None. Every shape in this repository is internal to the Darkspyre repositories that consume it, so a shape change fixes
every caller in the same change (L1).

## Versions

Each library's version is `<net>.<major>.<minor>.<build>`, set by its property in `Directory.Build.props`, such as
`DarkspyreCommonGitVersion` for `Darkspyre.Common.Git`, `DarkspyreCommonMarkdownVersion` for `Darkspyre.Common.Markdown`,
`DarkspyreMobileComponentsVersion` for `Darkspyre.Mobile.Components` and `DarkspyreMobileMauiVersion` for
`Darkspyre.Mobile.Maui`. The first part is the .NET major version the libraries target.
The last part goes up only when the previous number was deployed, installed or distributed: a change takes one above the
last installed or published number, and a number already above that stays. Each library's csproj sets `<Version>` from
its property.
