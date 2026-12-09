# ContractRadar roadmap

## Milestone 1: bounded Find a Tender ingestion
- [x] Worker Service with typed HttpClient
- [x] PostgreSQL raw JSONB release store with idempotent upserts
- [x] Configurable lookback and page bounds
- [ ] Confirm API query and paging semantics against live responses
- [ ] Add fixture-based tests and error/retry behaviour
- [ ] Add Contracts Finder importer

## Milestone 2: cleaning-sector benchmark
- Parse OCDS award and contracting party fields.
- Identify CPV cleaning codes (starting with 90910000).
- Build a manually verified 100-contract golden dataset with source links.
- Model contract events; explicitly distinguish verified extensions from available extension options.
- Assess coverage, false positive rates, and replacement linkage against competitors.

## Principles
- Keep original source records and immutable evidence.
- Never manufacture an expiry date or treat estimated renewal as a confirmed tender.
- Avoid scraping where an official API or published download exists.
- Do not build subscriptions or sales UI until the benchmark supports the proposition.
