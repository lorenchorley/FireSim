# Releases

The record of every release. A release agent adds one row in the same merge that cuts the release, then pushes an annotated tag `vX.Y.Z`. Some agent environments refuse to push tags: then say so in the Tag column, and a later agent pushes it from this table.

| Version | versionCode | Release commit | Date | On `main` | Tag |
|---|---|---|---|---|---|
| 0.9.1 | 14 | `524860f1` test(e2e): a refused area is tapped although its button is marked as disabled (the code the gate ran on and the APK was built from; only documents changed after it) | 2026-12-25 | yes, the merge of `hotfix/0.9.1` | `v0.9.1`, on the merge commit on `main` |
| 0.9.0 | 13 | `ed67836` Release 0.9.0: gallery pictures 54 to 56 from a real desktop host (the code the gate ran on and the APK was built from; only documents changed after it) | 2026-12-23 | yes, `main` points at the merge of `release/0.9.0` | `v0.9.0`, on the merge commit on `main` |
| 0.8.0 | 12 | `7122c74` Release 0.8.0: version bump | 2026-11-07 | yes | `v0.8.0`, pushed on 2026-12-23 |
| 0.7.0 | 11 | `24938e1` Release 0.7.0: version 0.7.0, versionCode 11 | 2026-10-31 | no (before gitflow) | none |
| 0.6.0 | 10 | `145a7d2` Release 0.6.0 (versionCode 10): version files, gate record, screenshots | 2026-10-30 | no (before gitflow) | none |

Versions before 0.6.0 have no release commit in the history. Each release commit above carries the version in its `package.json`.
