variable "provider" {
  description = "Selected infrastructure provider adapter name. Must be chosen and approved before apply."
  type        = string

  validation {
	condition     = length(trimspace(var.provider)) > 0
	error_message = "provider must be explicitly selected and approved."
  }
}

variable "region" {
  description = "Legal region for the selected provider (RU pilot is subject to data/legal review)."
  type        = string
}

variable "domain" {
  description = "Public DNS name terminated by Caddy."
  type        = string
}

variable "instance_type" {
  description = "Provider-specific 4 vCPU / 6 GB instance size."
  type        = string
}

variable "image" {
  description = "Ubuntu LTS image reference."
  type        = string
}

variable "ssh_public_key" {
  description = "Deploy public key. Never provide a private key."
  type        = string
  sensitive   = true
}

variable "allowed_ssh_cidrs" {
  description = "CIDRs allowed to SSH. Empty is a review finding, not approval."
  type        = list(string)
  default     = []
}

variable "tags" {
  description = "Ownership, environment and cost tags."
  type        = map(string)
  default     = {}
}

output "selected_provider" {
  description = "Provider adapter chosen for this deployment."
  value       = var.provider
}

output "region" {
  description = "Region passed to the adapter."
  value       = var.region
}

# Provider implementations must add: ipv4, ipv6, instance_id, provider_metadata.
# See providers/provider-placeholder.tf.example.
