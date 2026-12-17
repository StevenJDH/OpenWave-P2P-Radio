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

# local_sensitive_file.file_permission = "0600" covers POSIX permissions but not
# inherited NTFS access-control entries. Native Windows Terraform runs need to
# secure the generated key for Windows OpenSSH after the file has been written.
# On Linux/macOS (including WSL), the absolute module path has no Windows drive
# prefix or UNC root, so this resource is not instantiated.
resource "terraform_data" "windows_ssh_private_key_acl" {
  count = (can(regex("^[A-Za-z]:", abspath(path.module))) || startswith(abspath(path.module), "\\\\")) ? 1 : 0

  # This also repairs a key from an earlier apply when this resource is first
  # introduced. A changed key or helper script retriggers the permissions fix.
  triggers_replace = [
    local_sensitive_file.ssh_private_key.id,
    filesha256("${path.module}/scripts/secure-ssh-private-key.ps1"),
  ]

  provisioner "local-exec" {
    # No cmd.exe quoting or shell-specific commands are needed. Escape any
    # apostrophes in project paths for PowerShell's single-quoted literals.
    interpreter = ["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command"]
    command     = "& '${replace(abspath("${path.module}/scripts/secure-ssh-private-key.ps1"), "'", "''")}' -KeyPath '${replace(abspath(local_sensitive_file.ssh_private_key.filename), "'", "''")}'"
  }
}
