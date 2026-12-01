# Security

Report exploitable issues privately through [GitHub's vulnerability reporting](https://github.com/tokrist/racktide/security/advisories/new). For ordinary gameplay bugs, use the public issue forms.

Supported security fixes target the latest published release. Include the affected version, a minimal reproduction and impact. Do not post session tokens, credentials or other people's files publicly.

Console listens on loopback only, validates Host/Origin and requires a per-process token for writes. Keep it local. It does not offer remote administration or co-op writes. The project makes no guaranteed response-time or support-lifetime commitment.
