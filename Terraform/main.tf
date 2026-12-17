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

# Single EC2 test host, public IPv4 but NO Elastic IP/NAT gateway/LB/new VPC.
resource "tls_private_key" "ssh" {
  algorithm = "RSA"
  rsa_bits  = 2048
}

resource "aws_key_pair" "openwave" {
  key_name_prefix = "${var.project_name}-"
  public_key      = tls_private_key.ssh.public_key_openssh
  tags            = local.common_tags
}

resource "local_sensitive_file" "ssh_private_key" {
  filename        = "${path.module}/openwave-test.pem"
  content         = tls_private_key.ssh.private_key_pem
  file_permission = "0600"
}

resource "aws_security_group" "openwave" {
  name_prefix = "${var.project_name}-"
  description = "Temporary OpenWave test host, SSH, optional public HTTPS, and relay UDP"
  vpc_id      = data.aws_vpc.default.id
  tags        = merge(local.common_tags, { Name = "${var.project_name}-sg" })
}

resource "aws_vpc_security_group_ingress_rule" "ssh" {
  security_group_id = aws_security_group.openwave.id
  description       = "SSH from configured administrator network"
  ip_protocol       = "tcp"
  from_port         = 22
  to_port           = 22
  cidr_ipv4         = var.ssh_allowed_cidr
}

resource "aws_vpc_security_group_ingress_rule" "relay" {
  for_each          = var.enable_relay_udp ? toset(local.relay_client_cidrs) : toset([])
  security_group_id = aws_security_group.openwave.id
  description       = "P2P relay UDP from configured testers"
  ip_protocol       = "udp"
  from_port         = var.relay_port
  to_port           = var.relay_port
  cidr_ipv4         = each.value
}

resource "aws_vpc_security_group_ingress_rule" "caster" {
  for_each          = var.enable_caster_udp ? toset(local.caster_client_cidrs) : toset([])
  security_group_id = aws_security_group.openwave.id
  description       = "P2P Caster UDP from configured testers"
  ip_protocol       = "udp"
  from_port         = var.caster_port
  to_port           = var.caster_port
  cidr_ipv4         = each.value
}

resource "aws_vpc_security_group_ingress_rule" "caddy_http" {
  count             = var.enable_public_discovery ? 1 : 0
  security_group_id = aws_security_group.openwave.id
  description       = "Public HTTP for Caddy ACME and HTTPS redirect"
  ip_protocol       = "tcp"
  from_port         = 80
  to_port           = 80
  cidr_ipv4         = "0.0.0.0/0"
}

resource "aws_vpc_security_group_ingress_rule" "caddy_https" {
  count             = var.enable_public_discovery ? 1 : 0
  security_group_id = aws_security_group.openwave.id
  description       = "Public HTTPS Discovery via Caddy"
  ip_protocol       = "tcp"
  from_port         = 443
  to_port           = 443
  cidr_ipv4         = "0.0.0.0/0"
}

resource "aws_vpc_security_group_egress_rule" "outbound" {
  security_group_id = aws_security_group.openwave.id
  description       = "OS packages, container pulls, ACME, upstream broadcaster, Route 53"
  ip_protocol       = "-1"
  cidr_ipv4         = "0.0.0.0/0"
}

resource "aws_instance" "openwave" {
  ami                         = data.aws_ssm_parameter.al2023_arm64.value
  instance_type               = var.instance_type
  subnet_id                   = sort(data.aws_subnets.default.ids)[0]
  vpc_security_group_ids      = [aws_security_group.openwave.id]
  associate_public_ip_address = true
  key_name                    = aws_key_pair.openwave.key_name
  iam_instance_profile        = local.ec2_role_required ? aws_iam_instance_profile.dns_updater[0].name : null

  # Avoid T4g "unlimited" surplus-CPU-credit charges.
  credit_specification {
    cpu_credits = "standard"
  }

  metadata_options {
    http_endpoint = "enabled"
    http_tokens   = "required"
  }

  root_block_device {
    volume_type           = "gp3"
    volume_size           = var.root_volume_gb
    encrypted             = true
    delete_on_termination = true
  }

  # Compress cloud-init user data to stay within the EC2 16 KiB raw payload limit.
  user_data_base64 = base64gzip(templatefile("${path.module}/templates/bootstrap.sh.tftpl", {
    aws_region                    = var.aws_region
    discovery_image               = var.discovery_image
    relay_image                   = var.relay_image
    caddy_image                   = var.caddy_image
    discovery_port                = var.discovery_local_port
    relay_port                    = var.relay_port
    relay_max_children            = var.relay_max_children
    relay_display_name            = var.relay_display_name
    relay_register_with_discovery = var.enable_relay_discovery_registration ? "true" : "false"
    relay_accept_uplink           = var.enable_relay_reverse_uplink ? "true" : "false"
    relay_identity_directory      = local.relay_identity_directory
    caster_image                  = var.caster_image
    caster_port                   = var.caster_port
    caster_max_children           = var.caster_max_children
    caster_display_name           = var.caster_display_name
    caster_repeat                 = var.enable_caster_repeat ? "true" : "false"
    caster_shuffle                = var.enable_caster_shuffle ? "true" : "false"
    caster_dns_hostname           = local.use_caster_dns ? local.caster_hostname : ""
    caster_media_directory        = local.caster_media_directory
    caster_identity_directory     = local.caster_identity_directory
    ghcr_auth_enabled             = local.ghcr_auth_enabled ? "true" : "false"
    ghcr_username                 = var.ghcr_username
    ghcr_token_ssm_parameter      = var.ghcr_token_ssm_parameter
    caddy_enabled                 = var.enable_public_discovery ? "true" : "false"
    discovery_hostname            = local.discovery_hostname
    relay_dns_hostname            = local.use_relay_dns ? local.relay_hostname : ""
    dns_enabled                   = local.dns_updater_ready ? "true" : "false"
    dns_zone_id                   = var.enable_route53_dns ? data.aws_route53_zone.existing[0].zone_id : ""
    dns_names                     = join("\n", local.dns_record_names)
    dns_ttl                       = var.dns_ttl
    dns_update_minutes            = var.dns_update_interval_minutes
  }))

  # Intentional for a disposable test host; changes to bootstrap/mode replace EC2.
  user_data_replace_on_change = true

  tags        = merge(local.common_tags, { Name = var.project_name })
  volume_tags = local.common_tags

  lifecycle {
    precondition {
      condition     = var.caster_port != var.relay_port
      error_message = "Caster and Relay must use different UDP ports on the shared host."
    }
    precondition {
      condition     = length(distinct([for name in local.dns_record_names : lower(name)])) == length(local.dns_record_names)
      error_message = "Discovery, Caster, and Relay must use distinct enabled DNS hostnames."
    }
    precondition {
      condition     = (var.ghcr_username == "") == (var.ghcr_token_ssm_parameter == "")
      error_message = "Provide both ghcr_username and ghcr_token_ssm_parameter, or leave both empty."
    }
    precondition {
      condition     = !var.enable_relay_reverse_uplink || var.enable_relay_udp
      error_message = "Reverse uplink requires enable_relay_udp=true so the Caster can reach the Relay UDP port."
    }
    precondition {
      condition     = !var.enable_public_discovery || var.enable_route53_dns
      error_message = "Public Discovery requires enable_route53_dns=true so Caddy can obtain a valid certificate."
    }
    precondition {
      condition     = !var.enable_route53_dns || (length(local.domain) > 0 && length(local.domain) <= 253)
      error_message = "Set a valid route53_zone_name when enable_route53_dns=true."
    }
  }

  # Ensure optional DNS and GHCR IAM permissions are attached before boot.
  depends_on = [aws_iam_role_policy.dns_updater, aws_iam_role_policy.ghcr_token]
}
