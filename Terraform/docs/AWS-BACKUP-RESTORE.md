# Backup and Restoration on AWS

The Terraform deployment stores Caster media and private signing identities on the encrypted root EBS volume. These files survive container removal, service restarts, and EC2 stop/start, but are lost when the root volume is deleted during instance replacement or destruction. Back up the required data before applying infrastructure changes that replace the instance or running `terraform destroy`. See the [Terraform Deployment Guide](../README.md) for deployment and cleanup instructions.

## Data to preserve

The following paths are used on the EC2 instance:

| Path | Purpose |
| --- | --- |
| `/var/lib/openwave/caster-data/` | Caster station identity and private signing key. |
| `/var/lib/openwave/relay-data/` | Relay publisher identity and private signing key. |
| `/var/lib/openwave/caster-media/` | Uploaded audio files, folders, and playlists. |

The identity files are located at:

```text
/var/lib/openwave/caster-data/OpenWave P2P Radio/headless-caster-identity.txt
/var/lib/openwave/relay-data/OpenWave P2P Radio/headless-relay-publisher-identity.txt
```

Preserving the Caster identity retains the station ID and signing key. Preserving the Relay identity retains ownership of its directory registrations, independently of the upstream station identity. The Caster identity is created when broadcasting starts, while the Relay publisher identity is created when directory publication first becomes eligible. An unused service may not have an identity file yet. See [OpenWave Caster](../../docs/HEADLESS-CASTER.md) and [OpenWave Relay](../../docs/HEADLESS-RELAY.md) for general identity behavior.

## Prepare for backup

From the local `Terraform` directory, retrieve and execute the generated SSH command:

```bash
terraform output -raw ssh_command
```

Confirm the current EC2 public IPv4 address if the instance has been stopped and started since the last Terraform refresh. Before stopping the services, retain the selected Caster source and the complete upstream Relay invitation if the corresponding services have been configured:

```bash
sudo cat /etc/openwave/caster.source
sudo cat /etc/openwave/relay.invite
```

The Caster source is stored as a container path under `/music`. For subsequent startup, use the corresponding path relative to the upload directory. Stop the services being backed up to prevent changes during transfer. The following example disables automatic startup until the services are explicitly started again:

```bash
sudo systemctl disable --now openwave-caster openwave-relay
```

Unlike the OpenWave stop helpers, this command retains the saved source and invitation. If the original instance is to remain in service after backup, re-enable and start only the services that were previously enabled and running. For instance replacement, keep the old services stopped to avoid simultaneous use of the same signing identities.

## Back up using SSH

From a local Bash terminal in the `Terraform` directory, retrieve the SSH key path and instance address. Correct the `ip` value if the Terraform output is stale. Choose a private backup location outside the repository. The following example streams a compressed archive directly from EC2 to local storage without creating an additional copy of the private keys on the instance:

```bash
key=$(terraform output -raw ssh_private_key_path)
ip=$(terraform output -raw public_ip)
backup_dir="$HOME/openwave-backups"
archive="$backup_dir/openwave-$(date -u +%Y%m%dT%H%M%SZ).tar.gz"

umask 077
mkdir -p "$backup_dir"
chmod 700 "$backup_dir"

ssh -T -i "$key" "ec2-user@$ip" \
    'sudo -n tar -C /var/lib/openwave -czf - caster-data relay-data caster-media' \
    > "$archive"
```

The example assumes that all three directories exist. Omit directories that have not been created or are not required in the backup. The `sudo` command is necessary because the identity directories are accessible only to their owning container UID and privileged accounts. The `-T` option prevents terminal allocation so that the binary archive can be transferred without modification. Passwordless `sudo` access is required for the remote archive command.

Confirm that the SSH command completed successfully, then verify archive integrity and inspect the file list before replacing or destroying the instance:

```bash
gzip -t "$archive" && tar -tzf "$archive"
```

Ensure the expected identity files and media are present. A failed transfer or incomplete archive is not a valid backup. Compression does not encrypt the archive, so store it on encrypted storage with restricted access. On native Windows, protect the backup directory using NTFS permissions rather than relying on Bash file modes alone.

## Back up using WinSCP on Windows

WinSCP can transfer the protected identity directories using SCP with an elevated remote shell. This requires an SSH account with passwordless `sudo` access. The elevated session has administrative access to the instance, so use it only for backup and restoration rather than routine media uploads. No additional inbound network port or direct root SSH login is required.

### Convert the SSH private key

Retrieve the PEM file location from the local Terraform directory if needed:

```bash
terraform output -raw ssh_private_key_path
```

Now perform the following steps:

1. Open WinSCP and select `Tools > Run PuTTYgen` from the Login window. Depending on the version, the menu item may be named `PuTTYgen`.
2. In PuTTYgen, select `Conversions > Import key` and open the Terraform-generated PEM file.
3. Optionally set a key passphrase to protect the converted private key, then select `Save private key` and save the file with a `.ppk` extension.

The PPK is another copy of the SSH private key, not a Caster or Relay signing identity. Keep both SSH key files private. Converting the key does not change the EC2 key pair or require an infrastructure update.

### Configure the WinSCP session

In the Login window, configure the following settings:

| Setting | Value |
| --- | --- |
| File protocol | `SCP` |
| Host name | Current EC2 public IPv4 address or an applicable DNS hostname. |
| Port number | `22` |
| User name | `ec2-user` |
| Password | Leave blank. |

Then perform the following steps:

1. Select `Advanced` to open Advanced Site Settings.
2. Under `SSH > Authentication`, set `Private key file` to the saved `.ppk` file.
3. Under `Environment > SCP/Shell`, change `Shell` from `Default` to `sudo -s`.
4. Confirm the settings and select `Login`. Verify the server's SSH host key before accepting it. Enter the private key passphrase if prompted.

Navigate to `/var/lib/openwave` in the remote file panel and download the required `caster-data`, `relay-data`, and `caster-media` directories to a protected local backup location. Retain the directory structure, including the `OpenWave P2P Radio` subdirectories and identity filenames. Use binary transfer mode to preserve the identity files exactly. Verify that the expected files have been transferred without opening or exposing their contents. Disconnect the elevated session when finished and use an ordinary, non-elevated session for subsequent media uploads.

See the WinSCP documentation for [PuTTYgen](https://winscp.net/eng/docs/ui_puttygen), [SSH authentication settings](https://winscp.net/eng/docs/ui_login_authentication), and [changing the remote user](https://winscp.net/eng/docs/faq_su). If passwordless elevation is unavailable, the SCP shell method cannot be used as described. Do not relax identity file permissions or SSH authentication requirements to enable transfers.

## Restore data after instance replacement

Deploy the replacement instance using the [Terraform Deployment Guide](../README.md) and allow bootstrap to complete. Retrieve the new SSH command and confirm the current address before connecting. Keep Caster and Relay stopped until restoration and permission checks are complete. Restore only trusted backup files to their corresponding service directories, and do not overwrite a different existing signing identity without first preserving it.

### Restore an SSH archive

From the local Bash terminal, select the verified archive and retrieve the SSH connection details for the replacement instance:

```bash
key=$(terraform output -raw ssh_private_key_path)
ip=$(terraform output -raw public_ip)
archive="$HOME/openwave-backups/REPLACE_WITH_BACKUP_FILENAME.tar.gz"
```

Check the archive integrity and contents before restoring. The archive created by the backup procedure contains paths relative to `/var/lib/openwave`. Extract it using the following command:

```bash
ssh -T -i "$key" "ec2-user@$ip" \
    'sudo -n tar --numeric-owner --same-owner --same-permissions -C /var/lib/openwave -xzf -' \
    < "$archive"
```

This restores the stored Unix ownership and permissions. These values must still be checked against the container images used on the replacement instance before starting either service.

### Restore using WinSCP

Connect to the replacement EC2 instance using the elevated SCP session described above, updating the host and PPK file if necessary. Verify the replacement instance's SSH host key independently. Upload the backed-up directories to `/var/lib/openwave` in binary transfer mode, preserving the original directory structure. Do not place identity files in `caster-media`. Ownership and permissions may differ from the original instance after a Windows file transfer, so apply the permission correction in the next section before starting the services.

### Restore ownership and permissions

The Terraform startup helpers prepare the top-level identity directories with mode `0700` and ownership corresponding to the non-root UID declared by the respective container image. Restored nested directories and identity files must also have the correct ownership and permissions. Determine the UID from the image configured for the destination service rather than assuming a fixed numeric value. The following example is run on EC2 for the Caster, using the default image reference. Replace the image reference with the actual `caster_image` value used for the deployment.

```bash
image='ghcr.io/stevenjdh/openwave-caster:main'
identity_dir='/var/lib/openwave/caster-data'

sudo /usr/local/bin/openwave-pull-image "$image" &&
    app_uid=$(sudo docker image inspect --format '{{.Config.User}}' "$image") &&
    [[ "$app_uid" =~ ^[1-9][0-9]*$ ]] &&
    sudo chown -R "$app_uid:root" "$identity_dir" &&
    sudo find "$identity_dir" -type d -exec chmod 700 {} + &&
    sudo find "$identity_dir" -type f -exec chmod 600 {} +
```

For the Relay, repeat the same commands with the configured `relay_image` reference and `/var/lib/openwave/relay-data` as `identity_dir`. The default Relay image is `ghcr.io/stevenjdh/openwave-relay:main`. The image pull helper supports the deployment's private GHCR configuration. If the pull, UID check, or permission correction fails, resolve the error before starting the affected service. Apply these commands only to restored identity directories, not the media directory.

If Caster media was restored, return ownership to the SSH account and ensure the container can read the files through the `ec2-user` supplementary group:

```bash
sudo chown -R ec2-user:ec2-user /var/lib/openwave/caster-media
sudo chmod -R u+rwX,g+rX,o-rwx /var/lib/openwave/caster-media
sudo chmod 750 /var/lib/openwave/caster-media
```

Inspect the restored identity file ownership and mode without displaying the private key contents. Run the following commands for the identities that were restored:

```bash
sudo stat -c '%a %u:%g %n' \
    '/var/lib/openwave/caster-data/OpenWave P2P Radio/headless-caster-identity.txt'
sudo stat -c '%a %u:%g %n' \
    '/var/lib/openwave/relay-data/OpenWave P2P Radio/headless-relay-publisher-identity.txt'
```

The identity files must have mode `600` and be owned by the non-root UID of the corresponding container image. The restored identity directories must have mode `700` and remain inaccessible to unrelated accounts. For byte-level verification, compare SHA-256 checksums of the original and restored identity files using `sudo sha256sum` with their respective paths. Record the original checksums before instance replacement and keep them with the backup. This verifies the transferred files without displaying the private keys.

## Restart and verify

Start the required services using their original source selection or the current upstream invitation. For example:

```bash
sudo openwave-start-caster 'Station/playlist.m3u8'
sudo openwave-start-relay 'openwave://join/PASTE_FULL_INVITATION'
```

Use the applicable commands rather than starting both services unnecessarily. See [Headless Caster Deployment on AWS](AWS-HEADLESS-CASTER.md) and [Reverse Uplink Deployment on AWS](AWS-REVERSE-UPLINK.md) for service-specific configuration. In reverse uplink mode, configure the upstream Caster with the replacement Relay's current endpoint before broadcasting.

Inspect the applicable service logs using `sudo journalctl -u openwave-caster -f` or `sudo journalctl -u openwave-relay -f`. Compare the restored Caster station ID and public key with those in the original station invitation, and confirm Relay directory registration if enabled. Verify playback from a remote Tuner. Preserving the signing identities does not preserve the public IPv4 address of a replaced instance. Check DNS records, UDP access rules, and advertised endpoints, and distribute updated invitations when necessary.

## Security considerations

Identity files contain private signing keys. Loss of the Caster key requires a new station identity, while loss of the Relay publisher key prevents further updates to registrations owned by that key. Keep backups encrypted and access-restricted, separate from uploaded media, and outside version control. Protect the PEM and PPK files, Terraform state, state backups, and saved plan files as well. The SSH private key grants access to the instance and is distinct from the application signing identities. The generated SSH key is stored in Terraform state. Do not expose identity directories over public file services or reuse a restored signing identity concurrently on separate active instances.
