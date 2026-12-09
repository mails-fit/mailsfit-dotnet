# Contributing

1. .NET SDK 8 or newer.
2. `dotnet test` runs the xUnit suite against a mock `HttpMessageHandler` (no network).
3. `dotnet format MailsFit.sln --verify-no-changes` must pass; the library builds with warnings as errors for both `net8.0` and `netstandard2.0`.
4. Keep System.Text.Json the only dependency (netstandard2.0 only). Add a test for every behaviour change.
5. Bump `<Version>` in `src/MailsFit/MailsFit.csproj` and `MailsFitClient.Version` together, and add a `CHANGELOG.md` entry.

Releases are cut by pushing a `v*` tag; `release.yml` packs and publishes to NuGet with trusted publishing.
Report security issues privately through https://mails.fit rather than in a public issue.
