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

# Terraform owns initial DNS record creation and cleanup. The on-instance
# updater (if enabled) only UPSERTs already existing records after an IP change.
resource "aws_route53_record" "discovery" {
  count   = var.enable_public_discovery && var.enable_route53_dns ? 1 : 0
  zone_id = data.aws_route53_zone.existing[0].zone_id
  name    = local.discovery_hostname
  type    = "A"
  ttl     = var.dns_ttl
  records = [aws_instance.openwave.public_ip]
}

resource "aws_route53_record" "relay" {
  count   = local.use_relay_dns ? 1 : 0
  zone_id = data.aws_route53_zone.existing[0].zone_id
  name    = local.relay_hostname
  type    = "A"
  ttl     = var.dns_ttl
  records = [aws_instance.openwave.public_ip]
}

resource "aws_route53_record" "caster" {
  count   = local.use_caster_dns ? 1 : 0
  zone_id = data.aws_route53_zone.existing[0].zone_id
  name    = local.caster_hostname
  type    = "A"
  ttl     = var.dns_ttl
  records = [aws_instance.openwave.public_ip]
}
