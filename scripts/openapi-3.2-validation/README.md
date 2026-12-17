# OpenWave :: OpenAPI 3.2.x Offline Validation Bundle

![Maintenance](https://img.shields.io/badge/yes-4FCA21?label=maintained&style=flat)
![GitHub](https://img.shields.io/github/license/StevenJDH/OpenWave-P2P-Radio)

This validation bundle provides the official OpenAPI 3.2.x meta-schemas and supporting JSON Schema resources for validating the OpenWave Discovery REST API specification. Validation runs locally without requiring external schema retrieval or additional dependencies in the Discovery application.

[![Buy me a coffee](https://img.shields.io/static/v1?label=Buy%20me%20a&message=coffee&color=important&style=flat&logo=buy-me-a-coffee&logoColor=white)](https://www.buymeacoffee.com/stevenjdh)

## Bundle

The following table identifies the four bundled OpenAPI schemas, their canonical source identifiers, and their respective purposes. Schema contents have been verified against the official `OAI/spec.openapis.org` repository, although JSON formatting may differ from the upstream files.

| Local file (under `schemas/openapi/`) | Canonical `$id` | Purpose |
|---|---|---|
| `schema-2026-11-12.json` | [schema](https://spec.openapis.org/oas/3.2/schema/2026-11-12) | OpenAPI document structure, without Schema Object dialect validation |
| `schema-base-2026-11-12.json` | [schema-base](https://spec.openapis.org/oas/3.2/schema-base/2026-11-12) | Structural validation plus Schema Object dialect validation |
| `dialect-2026-02-26.json` | [dialect](https://spec.openapis.org/oas/3.2/dialect/2026-02-26) | OpenAPI 3.2 Schema Object dialect |
| `meta-2026-02-26.json` | [meta](https://spec.openapis.org/oas/3.2/meta/2026-02-26) | OpenAPI-specific JSON Schema vocabulary |

The `schema-base` resource references the structural schema and supplies the dynamic Schema Object anchor. The dialect combines the standard JSON Schema Draft 2020-12 meta-schema with the OpenAPI base vocabulary. All nine Draft 2020-12 resources are exported from the installed `jsonschema-specifications` 2025.9.1 registry into `schemas/json-schema/draft-2020-12/`. Their original `$id` values are preserved so URI references resolve offline.

## Usage

From the root of the repository, run:

```bash
dotnet run scripts/validate-openapi.cs
```

The script registers the local resources using their canonical `$id` values, checks the document against the structural schema and schema-base, and checks each `components.schemas` definition independently against the official OAS 3.2 dialect. Seven automatic positive/negative controls exercise required fields, nested and inline Schema Objects, dynamic references, and OAS vocabulary. If a control fails, validation stops rather than reporting a misleading pass. Errors include instance JSON pointers and keyword messages. Exit codes: `0` valid, `1` validation failure, `2` usage, parsing, or validator/setup failure.

The YAML reader supports JSON-compatible YAML 1.2 scalar types and rejects duplicate keys, non-string keys, non-finite numbers, custom tags, and merge keys. Quote status-code keys and strings that would otherwise be interpreted as numbers or booleans. Explicit scalar tags other than string/null are not supported. Numeric values are normalized without floating-point rounding. The script also accepts JSON documents and rejects duplicate JSON properties. Known JSON Schema formats are checked by the library, but unrecognized formats (such as OAS-specific formats without a registered implementation) are not asserted. This does not resolve application-document `$ref` targets, validate example instances or cryptographic signatures, or exercise HTTP endpoints.

## Provenance

Upstream: https://github.com/OAI/spec.openapis.org/tree/main/oas/3.2

Upstream Git blob identifiers (original formatting):

- schema: `5531b65d0fbc4843484ecf80654d5fef36dccc86`
- schema-base: `2da5d69cafc3917bc057db760c1ed27b05fa766e`
- dialect: `3eb6c15624a85ec64fa544f9a6c51354f05a9d60`
- meta: `1aef1d6418abff4b67b21ecd787194d7306ec990`

The OpenAPI license is reproduced from the supplied OpenAPI 3.2.1 release archive. The license from the installed JSON Schema resources package is also included. `SHA256SUMS` records the bundled JSON files, including their local serialization.

## Contributing
Thanks for your interest in contributing! There are many ways to contribute to this project. Get started [here](https://github.com/StevenJDH/.github/blob/main/docs/CONTRIBUTING.md).

## Do you have any questions?
Many commonly asked questions are answered in the FAQ:
[https://github.com/StevenJDH/OpenWave-P2P-Radio/wiki/FAQ](https://github.com/StevenJDH/OpenWave-P2P-Radio/wiki/FAQ)

## Want to show your support?

|Method          | Address                                                                                   |
|---------------:|:------------------------------------------------------------------------------------------|
|PayPal:         | [https://www.paypal.me/stevenjdh](https://www.paypal.me/stevenjdh "Steven's Paypal Page") |
|Cryptocurrency: | [Supported options](https://github.com/StevenJDH/StevenJDH/wiki/Donate-Cryptocurrency)    |
|GitHub:         | [Sponsor @StevenJDH](https://github.com/sponsors/StevenJDH "Sponsor @StevenJDH")          |


// Steven Jenkins De Haro ("StevenJDH" on GitHub)