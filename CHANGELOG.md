# Changelog

## 0.1.0

- First release: verify (single, no-wait, batch), credits, lists (create, upload, progress, download, monitoring), REST hooks with webhook signature verification, blocklist monitors, enrich, placement tests, tools, email finder, domain search and finder tasks.
- Async API with `CancellationToken`, typed errors, retries of 429/503 honouring `Retry-After`, automatic idempotency keys, `IHttpClientFactory` support.
- Targets `net8.0` and `netstandard2.0`.
