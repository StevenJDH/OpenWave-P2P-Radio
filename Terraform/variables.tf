# This file is part of OpenWave P2P Radio <https://github.com/StevenJDH/OpenWave-P2P-Radio>.
# Copyright (C) 2026-2027 Steven Jenkins De Haro.
#
# OpenWave P2P Radio is free software: you can redistribute it and/or modify
# it under the terms of the GNU General Public License as published by
# the Free Software Foundation, either version 3 of the License, or
# (at your option) any later version.
#
# OpenWave P2P Radio is distributed in the hope that it will be useful,
# but WITHOUT ANY WARRANTY; without even the implied warranty of
# MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
# GNU General Public License for more details.
#
# You should have received a copy of the GNU General Public License
# along with OpenWave P2P Radio.  If not, see <http://www.gnu.org/licenses/>.

# Every deployment choice is configured in terraform.tfvars, so no personal
# domain, source CIDR, or account identifier is embedded in this code.
variable "project_name" {
  description = "Short identifier used for EC2 and IAM resource names."
  type        = string
  default     = "openwave-test"
  validation {
    condition     = can(regex("^[a-z][a-z0-9-]{1,30}$", var.project_name))
    error_message = "Use 2-31 lowercase letters, digits or hyphens, beginning with a letter."
  }
}

variable "aws_region" {
  description = "AWS deployment region."
  type        = string
  default     = "eu-west-3"
}

variable "instance_type" {
  description = "ARM64/Graviton EC2 instance size."
  type        = string
  default     = "t4g.micro"
  validation {
    condition     = contains(["t4g.nano", "t4g.micro", "t4g.small", "t4g.medium"], var.instance_type)
    error_message = "Select an ARM64 T4g instance size: nano, micro, small or medium."
  }
}

variable "root_volume_gb" {
  description = "Encrypted gp3 root disk in GiB, with 8 GiB as the minimal default."
  type        = number
  default     = 8
  validation {
    condition     = var.root_volume_gb >= 8 && var.root_volume_gb <= 100 && floor(var.root_volume_gb) == var.root_volume_gb
    error_message = "root_volume_gb must be an integer from 8 to 100."
  }
}

variable "ssh_allowed_cidr" {
  description = "Your public IPv4 /32 for SSH, using a restricted CIDR (/24 or narrower)."
  type        = string
  nullable    = false
  validation {
    condition     = can(cidrhost(var.ssh_allowed_cidr, 0)) && length(split(".", split("/", var.ssh_allowed_cidr)[0])) == 4 && try(tonumber(split("/", var.ssh_allowed_cidr)[1]), 0) >= 24
    error_message = "Provide a valid restricted IPv4 CIDR, preferably YOUR_PUBLIC_IPV4/32 (not 0.0.0.0/0)."
  }
}

variable "enable_relay_udp" {
  description = "Open the Relay UDP port to allowed client CIDRs."
  type        = bool
  default     = true
}

variable "relay_allowed_cidrs" {
  description = "UDP listeners' public IPv4 CIDRs. An empty list (`[]`) inherits ssh_allowed_cidr. Avoid 0.0.0.0/0 unless deliberately testing open access."
  type        = list(string)
  default     = []
  validation {
    condition     = alltrue([for cidr in var.relay_allowed_cidrs : can(cidrhost(cidr, 0)) && length(split(".", split("/", cidr)[0])) == 4])
    error_message = "Every relay_allowed_cidrs entry must be an IPv4 CIDR."
  }
}

variable "enable_caster_udp" {
  description = "Open the Caster UDP port to allowed client CIDRs."
  type        = bool
  default     = true
}

variable "caster_allowed_cidrs" {
  description = "Caster UDP listeners' public IPv4 CIDRs. An empty list (`[]`) inherits ssh_allowed_cidr."
  type        = list(string)
  default     = []
  validation {
    condition     = alltrue([for cidr in var.caster_allowed_cidrs : can(cidrhost(cidr, 0)) && length(split(".", split("/", cidr)[0])) == 4])
    error_message = "Every caster_allowed_cidrs entry must be an IPv4 CIDR."
  }
}

variable "caster_port" {
  description = "UDP port used by OpenWave Caster."
  type        = number
  default     = 43120
  validation {
    condition     = var.caster_port >= 1024 && var.caster_port <= 65535 && floor(var.caster_port) == var.caster_port
    error_message = "caster_port must be an integer from 1024 to 65535."
  }
}

variable "caster_max_children" {
  description = "Maximum downstream peers for OpenWave Caster. Range: 1-128."
  type        = number
  default     = 3
  validation {
    condition     = try(var.caster_max_children >= 1 && var.caster_max_children <= 128 && floor(var.caster_max_children) == var.caster_max_children, false)
    error_message = "caster_max_children must be an integer from 1 to 128."
  }
}

variable "caster_display_name" {
  description = "Name of the headless Caster station."
  type        = string
  default     = "OpenWave AWS Caster"
  validation {
    condition     = can(regex("^[A-Za-z0-9 _-]{1,64}$", var.caster_display_name)) && trimspace(var.caster_display_name) != ""
    error_message = "Caster name must be 1-64 plain letters, digits, spaces, underscores or hyphens, and not blank."
  }
}

variable "enable_caster_repeat" {
  description = "Repeat the selected Caster source continuously."
  type        = bool
  default     = true
}

variable "enable_caster_shuffle" {
  description = "Shuffle the Caster playlist on each pass."
  type        = bool
  default     = false
}

variable "caster_image" {
  description = "Multi-platform Caster image from the same OpenWave release as Discovery."
  type        = string
  default     = "ghcr.io/stevenjdh/openwave-caster:main"
  validation {
    condition     = can(regex("^[A-Za-z0-9][A-Za-z0-9._/:-]+$", var.caster_image))
    error_message = "Enter a Docker image reference such as ghcr.io/example/caster:main."
  }
}

variable "discovery_local_port" {
  description = "Port used for loopback HTTP Discovery and the SSH tunnel."
  type        = number
  default     = 5080
  validation {
    condition     = var.discovery_local_port >= 1024 && var.discovery_local_port <= 65535 && floor(var.discovery_local_port) == var.discovery_local_port
    error_message = "discovery_local_port must be an integer from 1024 to 65535."
  }
}

variable "relay_port" {
  description = "UDP port used by OpenWave Relay."
  type        = number
  default     = 43122
  validation {
    condition     = var.relay_port >= 1024 && var.relay_port <= 65535 && floor(var.relay_port) == var.relay_port
    error_message = "relay_port must be an integer from 1024 to 65535."
  }
}

variable "relay_max_children" {
  description = "Maximum downstream peers for OpenWave Relay. Range: 1-128."
  type        = number
  default     = 5
  validation {
    condition     = try(var.relay_max_children >= 1 && var.relay_max_children <= 128 && floor(var.relay_max_children) == var.relay_max_children, false)
    error_message = "relay_max_children must be an integer from 1 to 128."
  }
}

variable "enable_relay_reverse_uplink" {
  description = "When true, start the Relay in Caster-to-Relay reverse uplink mode (--accept-uplink) rather than connecting outward to the Caster. A station invitation is still required."
  type        = bool
  default     = false
}

variable "enable_relay_discovery_registration" {
  description = "When true, Relay registers its connected endpoint with this instance's local Discovery service every 12 seconds."
  type        = bool
  default     = true
}

variable "relay_display_name" {
  description = "Relay station name in the generated invitation."
  type        = string
  default     = "OpenWave AWS Relay"
  validation {
    condition     = can(regex("^[A-Za-z0-9 _-]{1,64}$", var.relay_display_name))
    error_message = "Relay name must be 1-64 plain letters, digits, spaces, underscores or hyphens."
  }
}

variable "discovery_image" {
  description = "Multi-platform Discovery image. The `:main` tag is published by the OpenWave artifacts-only workflow."
  type        = string
  default     = "ghcr.io/stevenjdh/openwave-discovery:main"
  validation {
    condition     = can(regex("^[A-Za-z0-9][A-Za-z0-9._/:-]+$", var.discovery_image))
    error_message = "Enter a Docker image reference such as ghcr.io/example/discovery:main."
  }
}

variable "relay_image" {
  description = "Multi-platform Relay image from the same OpenWave release as Discovery."
  type        = string
  default     = "ghcr.io/stevenjdh/openwave-relay:main"
  validation {
    condition     = can(regex("^[A-Za-z0-9][A-Za-z0-9._/:-]+$", var.relay_image))
    error_message = "Enter a Docker image reference such as ghcr.io/example/relay:main."
  }
}

# Optional GHCR credentials: the token value is stored ONLY in AWS SSM.
variable "ghcr_username" {
  description = "GitHub username for authenticated Caster/Discovery/Relay GHCR pulls. Leave empty for public images."
  type        = string
  default     = ""
  validation {
    condition     = var.ghcr_username == "" || can(regex("^[A-Za-z0-9](?:[A-Za-z0-9-]{0,37}[A-Za-z0-9])?$", var.ghcr_username))
    error_message = "Use a valid GitHub username (1-39 letters, digits or interior hyphens)."
  }
}

variable "ghcr_token_ssm_parameter" {
  description = "Existing SSM Standard SecureString name containing a GHCR read:packages token. Leave empty for public images."
  type        = string
  default     = ""
  validation {
    condition     = var.ghcr_token_ssm_parameter == "" || (length(var.ghcr_token_ssm_parameter) <= 1011 && can(regex("^/[A-Za-z0-9_.-]+(?:/[A-Za-z0-9_.-]+)*$", var.ghcr_token_ssm_parameter)))
    error_message = "Use a parameter name such as /openwave/ghcr/token (letters, digits, dots, underscores, hyphens and slashes)."
  }
}

variable "caddy_image" {
  description = "Standard unmodified Caddy image (no third-party rate-limit module)."
  type        = string
  default     = "caddy:2.11.9-alpine"
  validation {
    condition     = can(regex("^[A-Za-z0-9][A-Za-z0-9._/:-]+$", var.caddy_image))
    error_message = "Enter an official Caddy Docker image reference such as caddy:2.11.9-alpine."
  }
}

variable "enable_public_discovery" {
  description = "Enable public HTTPS via standard Caddy and Route 53, otherwise, SSH tunnel only. Requires enable_route53_dns."
  type        = bool
  default     = false
}

variable "enable_route53_dns" {
  description = "Manage A records in an existing PUBLIC Route 53 hosted zone without creating a new zone."
  type        = bool
  default     = false
}

variable "route53_zone_name" {
  description = "Public hosted zone name, such as example.com. Never hardcode a personal domain in the module."
  type        = string
  default     = ""
  validation {
    condition     = var.route53_zone_name == "" || can(regex("^(?i:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?)(?:\\.[a-z0-9](?:[a-z0-9-]*[a-z0-9])?)*\\.?$", var.route53_zone_name))
    error_message = "Provide a normal DNS zone name such as example.com, or leave it empty when DNS is disabled."
  }
}

variable "discovery_subdomain" {
  description = "Single DNS label, e.g. discovery for discovery.example.com."
  type        = string
  default     = "discovery"
  validation {
    condition     = can(regex("^[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?$", var.discovery_subdomain))
    error_message = "Use a single valid DNS label, such as discovery."
  }
}

variable "enable_relay_dns" {
  description = "Publish a separate Relay A record even when public Discovery is off. Requires enable_route53_dns."
  type        = bool
  default     = true
}

variable "relay_subdomain" {
  description = "Single DNS label, e.g. relay for relay.example.com."
  type        = string
  default     = "relay"
  validation {
    condition     = can(regex("^[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?$", var.relay_subdomain))
    error_message = "Use a single valid DNS label, such as relay."
  }
}

variable "enable_caster_dns" {
  description = "Publish a separate Caster A record when enable_route53_dns is true."
  type        = bool
  default     = true
}

variable "caster_subdomain" {
  description = "Single DNS label, e.g. caster for caster.example.com."
  type        = string
  default     = "caster"
  validation {
    condition     = can(regex("^[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?$", var.caster_subdomain))
    error_message = "Use a single valid DNS label, such as caster."
  }
}

variable "dns_ttl" {
  description = "TTL of the Route 53 A records (seconds)."
  type        = number
  default     = 60
  validation {
    condition     = var.dns_ttl >= 30 && var.dns_ttl <= 3600 && floor(var.dns_ttl) == var.dns_ttl
    error_message = "dns_ttl must be an integer from 30 to 3600 seconds."
  }
}

variable "enable_dns_updater" {
  description = "On-host systemd timer updates existing A records after the EC2's auto public IPv4 changes without static AWS credentials."
  type        = bool
  default     = true
}

variable "dns_update_interval_minutes" {
  description = "How often the instance checks whether its A records need updating."
  type        = number
  default     = 5
  validation {
    condition     = var.dns_update_interval_minutes >= 1 && var.dns_update_interval_minutes <= 60 && floor(var.dns_update_interval_minutes) == var.dns_update_interval_minutes
    error_message = "dns_update_interval_minutes must be an integer from 1 to 60."
  }
}
