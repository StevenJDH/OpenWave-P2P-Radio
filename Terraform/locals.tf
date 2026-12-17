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

locals {
  # Inputs are generic; the user's domain appears only in terraform.tfvars.
  domain             = trimsuffix(lower(var.route53_zone_name), ".")
  discovery_hostname = "${var.discovery_subdomain}.${local.domain}"
  relay_hostname     = "${var.relay_subdomain}.${local.domain}"
  caster_hostname    = "${lower(var.caster_subdomain)}.${local.domain}"

  relay_client_cidrs  = length(var.relay_allowed_cidrs) > 0 ? var.relay_allowed_cidrs : [var.ssh_allowed_cidr]
  caster_client_cidrs = length(var.caster_allowed_cidrs) > 0 ? var.caster_allowed_cidrs : [var.ssh_allowed_cidr]

  caster_media_directory    = "/var/lib/openwave/caster-media"
  caster_identity_directory = "/var/lib/openwave/caster-data"
  relay_identity_directory  = "/var/lib/openwave/relay-data"

  # DNS for Caster and Relay can be enabled even when Discovery remains private.
  use_relay_dns  = var.enable_route53_dns && var.enable_relay_dns
  use_caster_dns = var.enable_route53_dns && var.enable_caster_dns
  dns_record_names = concat(
    var.enable_public_discovery ? [local.discovery_hostname] : [],
    local.use_relay_dns ? [local.relay_hostname] : [],
    local.use_caster_dns ? [local.caster_hostname] : []
  )
  dns_updater_ready = var.enable_route53_dns && var.enable_dns_updater && length(local.dns_record_names) > 0

  # Empty values retain anonymous pulls; both values enable GHCR authentication.
  ghcr_auth_enabled = var.ghcr_username != "" && var.ghcr_token_ssm_parameter != ""
  ec2_role_required = local.dns_updater_ready || local.ghcr_auth_enabled

  common_tags = {
    Project   = var.project_name
    ManagedBy = "Terraform"
    Purpose   = "OpenWave-P2P-Radio-Test"
  }
}
