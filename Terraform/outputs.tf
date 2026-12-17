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

output "instance_id" {
  description = "EC2 instance ID"
  value       = aws_instance.openwave.id
}

output "public_ip" {
  description = "Auto-assigned public IPv4, not an Elastic IP"
  value       = aws_instance.openwave.public_ip
}

output "ssh_private_key_path" {
  description = "Local SSH private key. Keep private, never commit"
  value       = abspath(local_sensitive_file.ssh_private_key.filename)
}

output "ssh_command" {
  description = "Copy into PowerShell or a shell with OpenSSH"
  value       = "ssh -i \"${abspath(local_sensitive_file.ssh_private_key.filename)}\" ec2-user@${aws_instance.openwave.public_ip}"
}

output "discovery_tunnel_command" {
  description = "SSH tunnel to private HTTP Discovery"
  value       = "ssh -i \"${abspath(local_sensitive_file.ssh_private_key.filename)}\" -N -L ${var.discovery_local_port}:127.0.0.1:${var.discovery_local_port} ec2-user@${aws_instance.openwave.public_ip}"
}

output "discovery_private_url" {
  value = "http://127.0.0.1:${var.discovery_local_port}"
}

output "discovery_public_url" {
  description = "Public HTTPS URL when enabled, otherwise null"
  value       = var.enable_public_discovery ? "https://${local.discovery_hostname}" : null
}

output "relay_host" {
  description = "Use this DNS hostname (if enabled) or ephemeral IP in Relay invitations"
  value       = local.use_relay_dns ? local.relay_hostname : aws_instance.openwave.public_ip
}

output "relay_port" {
  value = var.relay_port
}

output "relay_identity_directory" {
  description = "EC2 persistent Relay data directory containing a private publisher signing key"
  value       = local.relay_identity_directory
}

output "dns_updater_enabled" {
  value = local.dns_updater_ready
}

output "caster_host" {
  description = "Use this DNS hostname (if enabled) or ephemeral IP in Caster invitations"
  value       = local.use_caster_dns ? local.caster_hostname : aws_instance.openwave.public_ip
}

output "caster_port" {
  value = var.caster_port
}

output "caster_media_directory" {
  description = "EC2 upload directory for audio and playlists"
  value       = local.caster_media_directory
}

output "caster_identity_directory" {
  description = "EC2 persistent Caster data directory containing a private signing key"
  value       = local.caster_identity_directory
}
