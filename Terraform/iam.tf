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

# Reuse the existing Terraform resource address for the optional EC2 role.
# The role is required for Route 53 updates and/or authenticated GHCR pulls.
resource "aws_iam_role" "dns_updater" {
  count              = local.ec2_role_required ? 1 : 0
  name_prefix        = "${var.project_name}-dns-"
  assume_role_policy = data.aws_iam_policy_document.ec2_trust[0].json
  tags               = local.common_tags
}

resource "aws_iam_role_policy" "dns_updater" {
  count  = local.dns_updater_ready ? 1 : 0
  name   = "openwave-route53-record-updater"
  role   = aws_iam_role.dns_updater[0].id
  policy = data.aws_iam_policy_document.dns_updater[0].json
}

resource "aws_iam_instance_profile" "dns_updater" {
  count       = local.ec2_role_required ? 1 : 0
  name_prefix = "${var.project_name}-dns-"
  role        = aws_iam_role.dns_updater[0].name
  tags        = local.common_tags
}

# Only grant access to the one named SSM parameter; no secret value is read by Terraform.
resource "aws_iam_role_policy" "ghcr_token" {
  count  = local.ghcr_auth_enabled ? 1 : 0
  name   = "openwave-ghcr-token-read"
  role   = aws_iam_role.dns_updater[0].id
  policy = data.aws_iam_policy_document.ghcr_token[0].json
}
