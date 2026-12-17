# Windows SSH Private Key Permissions

On native Windows, Terraform's `local_sensitive_file` resource can create the `openwave-test.pem` file with inherited NTFS permissions even when `file_permission = "0600"` is specified. Windows OpenSSH rejects private keys that are accessible to unrelated accounts, including orphaned `UNKNOWN\UNKNOWN` security identifiers (SIDs).

The `ssh-key-permissions.tf` configuration and its associated PowerShell helper automatically restrict private key permissions on native Windows:

1. Terraform generates and writes `openwave-test.pem`.
2. The `terraform_data.windows_ssh_private_key_acl` resource runs the PowerShell helper after the file is created.
3. The helper disables NTFS ACL inheritance, removes existing explicit access rules by SID, assigns ownership to the current Windows account, and grants access only to that account.
4. The helper verifies the resulting permissions and fails `terraform apply` if verification is unsuccessful.

No usernames or machine-specific SIDs are hardcoded. Linux and macOS use standard `0600` file permissions without invoking PowerShell. Windows detection supports drive-letter and UNC paths. Terraform running under Windows Subsystem for Linux (WSL) is treated as running on Linux.

## Deployment and verification

From the Terraform directory in Windows PowerShell:

```powershell
terraform plan -out terraform.tfplan
terraform apply "terraform.tfplan"

# Confirm only the current account can access the key.
icacls .\openwave-test.pem

# Copy and run the generated SSH command.
terraform output -raw ssh_command
```

The permissions correction runs when the ACL resource is created, the key is replaced, or the helper script changes. It does not continuously monitor file permissions. If permissions are subsequently modified, the PowerShell helper can be run manually:

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File ".\scripts\secure-ssh-private-key.ps1" -KeyPath ".\openwave-test.pem"
```

## Security considerations

The PEM file may temporarily inherit NTFS permissions before the PowerShell helper restricts access. Avoid shared or untrusted deployment directories. The `tls_private_key` resource stores the generated private key in Terraform state. Protect the PEM file, Terraform state files, state backups, and saved plan files. These files must not be committed to version control.