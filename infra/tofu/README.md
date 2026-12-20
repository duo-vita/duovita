# OpenTofu — provider adapter skeleton

The infrastructure provider is **not selected**. This directory intentionally contains no
provider block, credentials or fabricated resources. It defines the adapter contract that a
provider-specific implementation must satisfy after a legal/region/provider decision.

## Adapter interface

Inputs (variables in `variables.tf`):

| Variable | Purpose |
|---|---|
| `provider` | Selected adapter name; must be explicitly approved |
| `region` | Legal region for the selected provider |
| `domain` | Public DNS name for Caddy/HTTPS |
| `instance_type` | 4 vCPU / 6 GB class size (provider-specific mapping) |
| `image` | Ubuntu LTS image reference |
| `ssh_public_key` | Deploy key (never a private key) |
| `allowed_ssh_cidrs` | Restrict SSH; empty means "not yet restricted" and must be flagged |
| `tags` | Ownership/cost tags |

Required outputs of a provider implementation:

| Output | Purpose |
|---|---|
| `ipv4` | Public IPv4 for DNS and firewall |
| `ipv6` | Public IPv6 when available |
| `instance_id` | Provider handle for incident response |
| `provider_metadata` | Region/zone/size used in evidence |

## Placeholder

Copy `providers/provider-placeholder.tf.example` to `providers/<provider>.tf`, implement the
provider block, compute instance (Ubuntu LTS, 4 vCPU/6 GB), firewall (22 restricted, 80, 443),
DNS record for `var.domain`, and the outputs above. Use remote state with encryption and no
credentials in Git. Do not run `tofu apply` without human approval.

## State and secrets

- Remote state with encryption and restricted access; no local state with secrets.
- Credentials via environment/secret manager, never `*.tfvars` in Git.
- `.terraform/` and `*.tfstate*` are gitignored.
