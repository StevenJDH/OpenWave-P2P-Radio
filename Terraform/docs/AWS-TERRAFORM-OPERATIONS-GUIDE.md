# AWS Terraform Operations Guide

Command and troubleshooting reference for the [OpenWave P2P Radio Terraform Test Deployment](../README.md) on AWS. The default configuration uses Amazon Linux 2023 ARM64, a `t4g.micro` EC2 instance, and an 8 GiB encrypted gp3 EBS root volume in Paris (`eu-west-3`). Discovery runs automatically in Docker. The deployment supports headless Caster and Relay, private or public Discovery, Caddy HTTPS, Route 53 DNS, and optional private GHCR image pulls.

Run local Terraform and AWS CLI commands from the repository's `Terraform` directory in Bash unless PowerShell is specified. Run commands identified as EC2 commands in an SSH session on the instance. Substitute the configured region, ports, addresses, paths, image tags, and full station invitations in examples. The Discovery examples use the Terraform default `discovery_local_port` of `5080`, rather than the standalone application default of `5000`.

## Estimated operating costs

The estimates cover the default deployment in Paris (`eu-west-3`) with a Linux On-Demand `t4g.micro` instance and an 8 GiB gp3 EBS root disk. Both tables show totals with and without the monthly Route 53 hosted zone fee. When Route 53 DNS is enabled, Terraform adds records to an existing public hosted zone without creating another one. All amounts are in USD for a 24-hour day or a 30-day month (720 hours). Totals are rounded after adding the individual charges.

### Running instance

While the instance runs, EC2 compute and the automatically assigned public IPv4 address cost a combined $0.0144 per hour. The root disk remains billable for as long as it is provisioned.

| Resource while EC2 is running | Approx. cost per day | Approx. cost per 30-day month | Notes |
| --- | ---: | ---: | --- |
| EC2 compute (`t4g.micro`) | $0.226 | $6.77 | Linux On-Demand at $0.0094 per hour. |
| 8 GiB gp3 EBS root disk | $0.025 | $0.74 | Based on a historical rate of $0.0928 per GiB-month. |
| Automatically assigned public IPv4 | $0.120 | $3.60 | $0.005 per hour while allocated. |
| One Standard SSM `SecureString` | $0.00 | $0.00 | Assumes standard throughput and the default AWS-managed KMS key. |
| Existing Route 53 hosted zone | $0.017 | $0.50 | Billed monthly without daily proration for each of the first 25 hosted zones. |
| Total without the hosted zone fee | $0.370 | $11.11 | Compute, storage, and public IPv4. |
| Total with the hosted zone fee | $0.387 | $11.61 | Includes one hosted zone. |

### Stopped instance

When the instance stops, compute charges end and AWS releases the automatically assigned public IPv4 address. The root disk and any existing hosted zone remain billable.

| Resource while EC2 is stopped | Approx. cost per day | Approx. cost per 30-day month | Notes |
| --- | ---: | ---: | --- |
| EC2 compute | $0.00 | $0.00 | Charges resume when started. |
| 8 GiB gp3 EBS root disk | $0.025 | $0.74 | Disk remains provisioned. |
| Automatically assigned public IPv4 | $0.00 | $0.00 | Released on stop. No Elastic IP is allocated. |
| One Standard SSM `SecureString` | $0.00 | $0.00 | Assumes standard throughput and the default AWS-managed KMS key. |
| Existing Route 53 hosted zone | $0.017 | $0.50 | Billed monthly without daily proration for each of the first 25 hosted zones. |
| Total without the hosted zone fee | $0.025 | $0.74 | Storage only. |
| Total with the hosted zone fee | $0.041 | $1.24 | Includes one hosted zone. |

### Intermittent use and additional charges

For intermittent use, the estimated 30-day cost is `$0.7424 + ($0.0144 × running hours)` without the hosted zone fee or `$1.2424 + ($0.0144 × running hours)` with it. Keeping the instance stopped for the full month saves about $10.37 in compute and public IPv4 charges. Outbound audio from Caster and Relay can incur data transfer charges. The estimates exclude data transfer, Route 53 DNS queries, EBS snapshots, extra provisioned IOPS or throughput, domain renewals, and taxes. AWS credits and Free Tier eligibility may reduce the final bill. See [Official References and Pricing Notes](#official-references-and-pricing-notes) for pricing sources.

## Terraform deployment and management

Run locally from the `Terraform` directory with AWS credentials configured.

| Command | Purpose |
| --- | --- |
| `terraform init` | Initialize the Terraform working directory and download providers. |
| `terraform fmt` | Reformat `.tf` files in Terraform's preferred style. |
| `terraform validate` | Validate Terraform configuration syntax and references. |
| `terraform plan` | Preview AWS changes, including destructive replacements. |
| `terraform apply` | Apply the reviewed infrastructure configuration. |
| `terraform output` | Show Terraform outputs. |
| `terraform output -raw instance_id` | Obtain the instance ID. |
| `terraform output -raw public_ip` | Read the IP last recorded in Terraform state; may be stale after EC2 restart. |
| `terraform output -raw ssh_private_key_path` | Show the path to the generated SSH private key. |
| `terraform output -raw ssh_command` | Print the suggested SSH connection command. |
| `terraform output -raw discovery_tunnel_command` | Print the SSH port-forwarding command for private Discovery. |
| `terraform output -raw discovery_private_url` | Show local private Discovery URL (normally `http://127.0.0.1:5080`). |
| `terraform output -raw discovery_public_url` | Show the public HTTPS Discovery URL when enabled. |
| `terraform output -raw relay_host` | Show the Relay hostname (or public IP if no Relay DNS). |
| `terraform output -raw relay_port` | Show the Relay UDP port (normally 43122). |
| `terraform output -raw relay_identity_directory` | Show the private Relay publisher data directory path, not its key contents. |
| `terraform output -raw caster_host` | Show the Caster hostname or public IP. An IP output may be stale after EC2 restart. |
| `terraform output -raw caster_port` | Show the Caster UDP port (normally 43120). |
| `terraform output -raw caster_media_directory` | Show the EC2 music and playlist upload directory. |
| `terraform output -raw caster_identity_directory` | Show the private Caster data directory path, not its key contents. |
| `terraform output dns_updater_enabled` | Confirm whether automatic Route 53 IP updating is configured. |
| `terraform destroy` | Destroy Terraform-managed resources, including the EC2 instance and its root disk. Not the same as stopping EC2. |

Typical deployment and validation workflow:

```bash
terraform init
terraform fmt
terraform validate
terraform plan -out terraform.tfplan
terraform apply terraform.tfplan
```

Changes to rendered EC2 user data trigger instance replacement because `user_data_replace_on_change = true` is configured. Replacement or destruction deletes the root volume, including saved service selections, uploaded media, and private signing identities. Review the plan before applying, and restore signing data before starting replacement services. See [Backup and Restoration on AWS](AWS-BACKUP-RESTORE.md) for the full procedure. The SSH private key is also stored in Terraform state by `tls_private_key`. Protect the PEM, state files, backups, and saved plans, and do not commit them.

### Important configuration reference

The following example illustrates a public Discovery deployment with reverse uplink and headless Caster support. Merge the applicable settings into `terraform.tfvars`, retaining the deployment-specific hosted zone, allowed CIDRs, and other required values. For standard Relay operation, set `enable_relay_reverse_uplink = false`. Public Discovery and DNS are optional.

```hcl
aws_region     = "eu-west-3"
instance_type  = "t4g.micro"
root_volume_gb = 8

enable_relay_udp     = true
relay_port           = 43122
discovery_local_port = 5080

enable_relay_reverse_uplink         = true
enable_relay_discovery_registration = true

# Headless Caster: manual first start after uploading media.
enable_caster_udp     = true
caster_allowed_cidrs  = []
caster_port           = 43120
caster_display_name   = "OpenWave AWS Caster"
enable_caster_repeat  = true
enable_caster_shuffle = false
enable_caster_dns     = true
caster_subdomain      = "caster"
caster_image          = "ghcr.io/stevenjdh/openwave-caster:main"

enable_public_discovery = true
enable_route53_dns      = true
enable_dns_updater      = true

ghcr_username            = "GitHubUser"
ghcr_token_ssm_parameter = "/openwave/ghcr/token"
```

`relay_allowed_cidrs = []` inherits `ssh_allowed_cidr`. That may block a Caster or Tuner on another network. For a restricted test, replace the placeholders with their public IPv4 `/32` addresses:

```hcl
relay_allowed_cidrs = [
  "CASTER_PUBLIC_IP/32",
  "TUNER_PUBLIC_IP/32"
]
```

Opening `0.0.0.0/0` to the Relay exposes UDP to the internet; do so only if intentionally testing public access and with appropriate protections. The separate `caster_allowed_cidrs` list controls the Caster UDP port and also inherits `ssh_allowed_cidr` when empty. Use the actual public IPv4 CIDRs of intended Tuners/Relays. Registration in Discovery does not override the security group. Caster and Relay must use distinct UDP ports.

For the full set of variables and deployment combinations, see [Inputs](../README.md#inputs) and [Service Visibility Modes](../README.md#service-visibility-modes).

## Stop and start the EC2 instance

In the AWS Console, open EC2 > Instances, select the instance, and choose Instance state > Stop instance or Start instance.

Alternatively, use the AWS CLI configured for the target AWS account. From the `Terraform` directory, retrieve the instance ID and set the deployment region.

In PowerShell:

```powershell
$instanceId = terraform output -raw instance_id
$region = "eu-west-3"
```

In Bash:

```bash
instanceId=$(terraform output -raw instance_id)
region="eu-west-3"
```

The following commands work in both PowerShell and Bash:

```bash
# Stop the instance and wait until stopped.
aws ec2 stop-instances --region "$region" --instance-ids "$instanceId"
aws ec2 wait instance-stopped --region "$region" --instance-ids "$instanceId"

# Describe instance status.
aws ec2 describe-instances --region "$region" --instance-ids "$instanceId" --query "Reservations[*].Instances[*].State.Name" --output text

# Start and wait for the running state.
aws ec2 start-instances --region "$region" --instance-ids "$instanceId"
aws ec2 wait instance-running --region "$region" --instance-ids "$instanceId"

# Query the current public IPv4 address directly from AWS.
aws ec2 describe-instances --region "$region" --instance-ids "$instanceId" --query "Reservations[0].Instances[0].PublicIpAddress" --output text
```

The `running` state does not guarantee that boot-time services are ready. Verify service status and DNS before testing.

| Behavior after a stop/start | What to expect |
| --- | --- |
| EBS root disk | Preserved; continues to be billed. |
| Public IPv4 | Usually changed because the auto-assigned address is released on stop. |
| Private IPv4 | Typically retained. |
| Discovery/Caddy/Relay/Caster systemd services | Enabled services start at boot. Caster is disabled until explicitly started; `openwave-stop-caster` disables it again. |
| Relay invitation | Retained across stop/start unless removed by `openwave-stop-relay` or manually deleted. Lost on replacement or destruction. |
| Relay publisher signing identity | Remains on the retained disk across service restarts, container replacement, EC2 stop/start, and `openwave-stop-relay`. EC2 replacement/destroy loses the disk. |
| Caster source, uploaded audio, and signing identity | Remain on the retained disk. Stopping Caster via its helper removes only the source selection; instance replacement/destroy loses the disk. |
| Route 53 updater | Should refresh configured A records after instance start; inspect logs to confirm. |
| Terraform `public_ip` output | May be stale until state is refreshed. Use the AWS CLI command above for the live IP. |

## SSH access and Windows private key permissions

### Private key permissions on Windows

Windows OpenSSH may reject a PEM file if unrelated accounts can access it. A typical error is:

```text
WARNING: UNPROTECTED PRIVATE KEY FILE!
Permissions for 'openwave-test.pem' are too open.
This private key will be ignored.
Permission denied (publickey,gssapi-keyex,gssapi-with-mic).
```

The Terraform deployment applies a Windows-specific permissions correction automatically. If the file permissions change later, run the helper locally from the `Terraform` directory in PowerShell:

```powershell
$key = terraform output -raw ssh_private_key_path
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File ".\scripts\secure-ssh-private-key.ps1" -KeyPath "$key"
icacls $key
```

For manual diagnosis, an orphaned account may appear as `UNKNOWN\UNKNOWN` with a numeric SID in the OpenSSH error. The `icacls /inheritance:r` option removes inherited entries, while `/grant:r` replaces grants only for the specified account. Neither removes unrelated explicit grants. If manual removal is required, use `icacls` with the exact SID or account reported for the file, not a generic `UNKNOWN` name. Do not apply recursive permission changes to the repository. See [Windows SSH Private Key Permissions](SSH-KEY-WINDOWS.md) and the [Microsoft icacls reference](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/icacls).

### SSH connection and first-time host fingerprint

From the Terraform directory:

```bash
terraform output -raw ssh_command
```

Copy and run the printed command, or use the current IP:

```bash
key=$(terraform output -raw ssh_private_key_path)
ssh -i "$key" ec2-user@CURRENT_PUBLIC_IP
```

On a first SSH connection, OpenSSH may display:

```text
The authenticity of host '...' can't be established.
ED25519 key fingerprint is SHA256:...
Are you sure you want to continue connecting (yes/no/[fingerprint])?
```

Verify unfamiliar host fingerprints before accepting them. Verify it from a trusted EC2 console session:

```bash
sudo ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub
```

If the verified fingerprint matches, accept it by entering `yes`. If an old public IP has subsequently been reassigned and its saved fingerprint no longer matches, verify the replacement host before removing an obsolete local record:

```bash
ssh-keygen -R OLD_PUBLIC_IP
```

## Private SSH tunnel and Discovery API verification

### Create the SSH tunnel

From the local `Terraform` directory, display the generated command:

```bash
terraform output -raw discovery_tunnel_command
terraform output -raw discovery_private_url
terraform output -raw discovery_public_url
```

Execute the generated tunnel command, or use the following equivalent example with the current public IP and configured port:

```bash
key=$(terraform output -raw ssh_private_key_path)
ssh -i "$key" -N -L 5080:127.0.0.1:5080 ec2-user@CURRENT_PUBLIC_IP
```

The terminal typically stays open without output: this is normal for `-N`. Keep it open while using the tunnel. Run HTTP checks in a second terminal or launch the desktop application. Use `curl.exe` in Windows PowerShell to avoid the `curl` alias.

### HTTP endpoint checks

| Run from | Command | Expected result / purpose |
| --- | --- | --- |
| EC2 | `curl -i http://127.0.0.1:5080/health` | HTTP `200 OK`, body `ok`. |
| EC2 | `curl -i http://127.0.0.1:5080/stations` | HTTP `200 OK`, JSON array. `[]` is valid if nothing is registered. |
| Windows with tunnel | `curl.exe -i http://127.0.0.1:5080/health` | Tests end-to-end private SSH port forwarding. |
| Windows with tunnel | `curl.exe -i http://127.0.0.1:5080/stations` | Retrieves the station listing through SSH. |
| Windows | `curl.exe -i https://discovery.example.com/health` | Tests DNS → Caddy HTTPS → Discovery. |
| Windows | `curl.exe -i https://discovery.example.com/stations` | Retrieves public station listing through Caddy. |

Important: Requesting `/` gives HTTP 404 because the Discovery API does not define a home page. Use `/health` and `/stations` for the checks below. An empty `[]` means the directory responded, not that station registration has been verified.

### Desktop testing

- In Discover, set the optional directory URL to `https://discovery.example.com` (or `http://127.0.0.1:5080` while using the SSH tunnel).
- Click `Browse directory`.
- To publish a broadcast, enable `Register broadcasts with directories` in Station, and configure the same registration URL.

The SSH tunnel carries directory HTTP traffic, not broadcast UDP traffic. Verify playback from a Tuner separately. See [OpenWave Discovery](../../docs/DISCOVERY.md) for the general directory documentation.

## EC2 bootstrap and container troubleshooting

### General troubleshooting commands (on EC2)

| Command | Purpose |
| --- | --- |
| `sudo cloud-init status --long` | Determine whether first-boot cloud-init completed or failed. |
| `sudo tail -n 100 /var/log/openwave-bootstrap.log` | Show OpenWave bootstrap progress and errors. |
| `sudo tail -n 100 /var/log/cloud-init-output.log` | Show cloud-init output, including package-manager failures. |
| `sudo docker ps` | List currently running containers. |
| `sudo docker ps -a` | Include stopped and failed containers. |
| `command -v docker` | Confirm Docker was installed. |
| `command -v curl` | Confirm curl is available. |
| `rpm -q curl-minimal` | Check for the Amazon Linux 2023 `curl-minimal` package. |
| `sudo ss -lunp` | Inspect UDP listening sockets. |

### Service status and logs (on EC2)

| Command | Purpose |
| --- | --- |
| `sudo systemctl status openwave-discovery` | Check Discovery status (`active (running)` expected). |
| `sudo systemctl status openwave-caddy` | Check Caddy's HTTPS reverse proxy. |
| `sudo systemctl status openwave-relay` | Check the Relay service. |
| `sudo systemctl status openwave-caster` | Check the headless Caster service (inactive before first manual start). |
| `sudo systemctl is-enabled openwave-caster` | Check whether Caster will resume on boot. |
| `sudo systemctl status openwave-dns-updater.timer` | Check the scheduled DNS updater. |
| `sudo journalctl -u openwave-discovery -n 100 --no-pager` | Read recent Discovery service logs. |
| `sudo journalctl -u openwave-caddy -n 100 --no-pager` | Read Caddy TLS / certificate logs. |
| `sudo journalctl -u openwave-relay -f` | Follow live Relay logs. Press Ctrl+C to stop following, not to stop the service. |
| `sudo journalctl -u openwave-caster -n 100 --no-pager` | Inspect recent Caster startup, tracks, registration and errors. |
| `sudo journalctl -u openwave-caster -f` | Follow the Caster broadcast, invitation and live logs. |
| `sudo journalctl -u openwave-dns-updater -n 50 --no-pager` | Check Route 53 updater runs. |
| `sudo docker logs --tail 50 openwave-discovery` | Inspect Discovery container logs. |
| `sudo docker logs --tail 50 openwave-relay` | Inspect the current Relay container logs while it exists. |
| `sudo docker logs --tail 50 openwave-caster` | Inspect current Caster container logs while it exists (`--rm` removes it on exit; use journalctl afterward). |
| `df -h /var/lib/openwave/caster-media` | Check remaining root disk capacity before uploading. |
| `du -sh /var/lib/openwave/caster-media` | Measure uploaded media size. |
| `sudo docker system df` | Inspect Docker image, container and volume space. |
| `sudo systemctl restart openwave-discovery` | Restart Discovery, including configured image-pull step. |
| `sudo systemctl restart openwave-relay` | Restart Relay with its saved invitation. |
| `sudo systemctl restart openwave-caster` | Restart Caster with its saved source; reload media/playlist and pull the configured image. |

### Bootstrap package conflict: `curl` and `curl-minimal`

If cloud-init reports a package conflict involving `curl` and `curl-minimal`, check whether bootstrap attempted `dnf install -y docker curl`. Amazon Linux 2023 already provides curl through `curl-minimal`. The Terraform template at `Terraform/templates/bootstrap.sh.tftpl` uses:

```bash
dnf install -y docker
```

A package conflict can stop bootstrap before any OpenWave systemd units are created. Check the bootstrap and cloud-init logs first. For a failed deployment using an outdated template, correct the source configuration and review the Terraform plan. Updating user data can replace the EC2 instance.

If preserving a failed instance is necessary, the following recovery procedure applies only when inspection confirms that `/var/lib/cloud/instance/scripts/part-001` is the OpenWave bootstrap script and contains the exact conflicting install command. Back up any existing data before attempting recovery. On EC2:

```bash
sudo grep -nF 'dnf install -y docker curl' /var/lib/cloud/instance/scripts/part-001
sudo install -m 700 /var/lib/cloud/instance/scripts/part-001 /root/openwave-bootstrap-retry.sh
sudo sed -i 's/dnf install -y docker curl/dnf install -y docker/' /root/openwave-bootstrap-retry.sh
sudo bash -n /root/openwave-bootstrap-retry.sh
```

Inspect the corrected script and run it only after confirming that its remaining actions are appropriate for the instance:

```bash
sudo bash /root/openwave-bootstrap-retry.sh
```

Do not routinely rerun bootstrap on a healthy instance. It rewrites configuration and may restart services. Cloud-init can retain the original failure status after manual recovery, so verify the actual services and logs separately. The current template does not require this workaround.

## Relay operations

The same service commands apply to standard Relay-to-Caster operation and reverse uplink. The mode is selected in `terraform.tfvars`:

```hcl
# Standard mode (default): false. Reverse uplink: true.
enable_relay_reverse_uplink = false
```

When enabled, the generated Relay startup helper adds `--accept-uplink` and waits for the Caster to connect. Both modes require the full upstream station invitation to establish the station identity. See [Reverse Uplink Deployment on AWS](AWS-REVERSE-UPLINK.md) and the [General Reverse Uplink Guide](../../docs/REVERSE-UPLINK.md).

### Start the Relay on EC2

Copy the complete station invitation from Station in the desktop application and use it in the following command on EC2:

```bash
sudo openwave-start-relay 'openwave://join/PASTE_THE_FULL_INVITATION'
```

Keep the surrounding single quotes so the shell does not interpret `&` inside the invitation's query string.

| Command | Purpose |
| --- | --- |
| `sudo openwave-start-relay 'openwave://join/...'` | Save invitation, enable the Relay systemd service and restart it. |
| `sudo systemctl status openwave-relay` | Confirm Relay is active. |
| `sudo journalctl -u openwave-relay -f` | Watch authentication, frame counts, connection losses and retries. |
| `sudo systemctl restart openwave-relay` | Restart using the existing saved invitation. |
| `sudo openwave-stop-relay` | Stop/disable Relay and remove its saved invitation; retain the private publisher identity. |
| `sudo grep -A3 "Reverse mode" /usr/local/bin/openwave-run-relay` | Inspect the installed helper's `--accept-uplink` logic. |
| `curl -s http://127.0.0.1:5080/stations` | Check connected Relay's directory advertisement. |

In reverse uplink mode, the Relay can initially report:

```text
Relay awaiting signed Caster reverse uplink on UDP port 43122.
Relay invite: openwave://join/...
```

This is normal: the Relay waits for outbound UDP initiated by the Caster, rather than trying to reach the Caster's possibly private address.

### Persistent Relay publisher identity

The Relay's private publisher identity is independent of the upstream Caster's station signing key and of the saved `openwave://` invitation. The Terraform deployment mounts `/var/lib/openwave/relay-data` at `/data` in the Relay container and sets `XDG_DATA_HOME=/data`. The startup helper creates the host directory with mode `0700` and ownership matching the container image's numeric non-root UID. The publisher key is loaded or created when directory registration is enabled and verified audio makes the Relay eligible to publish.

| Resource | Purpose |
| --- | --- |
| `/etc/openwave/relay.invite` | Saved upstream invitation; removed by `openwave-stop-relay`. |
| `/var/lib/openwave/relay-data` | Private persistent Relay data; mounted read/write at `/data`. |
| `/var/lib/openwave/relay-data/OpenWave P2P Radio/headless-relay-publisher-identity.txt` | Private publisher signing key; never print, share or commit it. |

Run the following on EC2 after Relay has received verified audio and registered:

| Command | Purpose |
| --- | --- |
| `sudo ls -ld /var/lib/openwave/relay-data` | Check directory ownership and permissions without exposing the key. |
| `sudo ls -l '/var/lib/openwave/relay-data/OpenWave P2P Radio/headless-relay-publisher-identity.txt'` | Check the key exists and inspect permissions without reading its contents. |
| `sudo docker inspect --format '{{.Config.User}}' openwave-relay` | Check the running container's configured non-root UID. |
| `sudo docker inspect --format '{{json .Mounts}}' openwave-relay` | Confirm the host Relay data directory is mounted at `/data`. |
| `sudo journalctl -u openwave-relay --no-pager -g 'Publisher fingerprint'` | Inspect the logged public fingerprint (not the private key). |

To verify persistence, note the publisher fingerprint, run `sudo systemctl restart openwave-relay`, allow verified audio and registration to resume, and compare the latest fingerprint with the previous one. It should remain unchanged. `sudo openwave-stop-relay` retains the key even though a full invitation is required on the next explicit start. If registration is disabled or audio has not yet been verified, the key may not exist yet; this is normal.

Keep the Relay and Caster private signing directories separate. Do not make them world-readable or expose them through the media upload directory or SFTP. Both are stored on the encrypted root EBS volume, not on independent EBS volumes. Securely back up all identities that need to be retained before EC2 replacement or destruction and restore them with the appropriate non-root ownership and restrictive permissions before starting the services. See [Backup and Restoration on AWS](AWS-BACKUP-RESTORE.md) for transfer and restoration procedures.

### Configure the desktop Caster for reverse uplink

For reverse uplink only, retrieve the advertised Relay host and port locally from Terraform:

```bash
terraform output -raw relay_host
terraform output -raw relay_port
```

From the directory containing the desktop executable, set the environment variables and launch the application. For example, on Windows in PowerShell:

```powershell
$env:OPENWAVE_REVERSE_UPLINK_HOST = "relay.example.com"
$env:OPENWAVE_REVERSE_UPLINK_PORT = "43122"
.\openwave-p2p-radio.exe
```

On Linux in Bash:

```bash
export OPENWAVE_REVERSE_UPLINK_HOST="relay.example.com"
export OPENWAVE_REVERSE_UPLINK_PORT="43122"
./openwave-p2p-radio
```

Use the actual Relay endpoint. The environment variables must be set before launching the desktop process. Start a LIVE or RECAST broadcast. Reverse uplink is independent of `OPENWAVE_STUN_*` settings. For further configuration, see the [General Reverse Uplink Guide](../../docs/REVERSE-UPLINK.md).

### Verify successful relay operation

On EC2:

```bash
sudo journalctl -u openwave-relay -f
curl -s http://127.0.0.1:5080/stations
```

In reverse uplink mode, look for `Connected - authenticated reverse uplink from ...` in the logs. In either mode, confirm that verified audio frames are arriving. When `enable_relay_discovery_registration = true`, the Relay announces after receiving verified audio its own public endpoint (`"role":"relay"`) to the local Discovery service.

On a separate Tuner, browse `https://discovery.example.com`, select the Relay endpoint and join; alternatively use the Relay invite printed in the logs. This verifies the actual audio path rather than just the registration.

Reverse uplink path: `Desktop Caster → outbound authenticated UDP → AWS Relay → remote Tuner`.

Security group: the configured Relay UDP port (default `43122`) must be allowed from the Caster and intended Tuner networks. Reverse uplink authenticates the broadcaster; it does not encrypt the audio or implement ICE/TURN.

## Headless Caster operations

The headless Caster service is installed by Terraform but does not pull its image, start broadcasting or enable boot startup until uploaded media is explicitly selected. Discovery runs independently. No Relay or reverse uplink is required to broadcast directly from EC2. The configured Caster image must support ARM64 (default tag `:main`). See [Headless Caster Deployment on AWS](AWS-HEADLESS-CASTER.md) for the full deployment procedure.

### Upload audio using SCP

Run locally from the `Terraform` directory. After an EC2 stop/start, update `ip` with the current public address from AWS before transferring files.

```bash
key=$(terraform output -raw ssh_private_key_path)
ip=$(terraform output -raw public_ip)
media=$(terraform output -raw caster_media_directory)

scp -i "$key" '/path/to/song.mp3' "ec2-user@${ip}:$media/"
scp -i "$key" -r '/path/to/Station' "ec2-user@${ip}:$media/"
```

The first command uploads a single audio file; the second uploads a folder, including its tracks and playlist. An SFTP client can use the same host, `ec2-user`, private key and destination `/var/lib/openwave/caster-media` over SSH port 22. No additional file-transfer port is needed. Stop Caster before modifying its active files. Only upload audio authorized for broadcasting.

The host upload directory is owned by `ec2-user` and mounted read-only at `/music` in Docker. The non-root Caster can access the SSH user's group. On EC2:

```bash
ls -lah /var/lib/openwave/caster-media
chmod -R g+rX /var/lib/openwave/caster-media
df -h /var/lib/openwave/caster-media
du -sh /var/lib/openwave/caster-media
```

Use supported MP3, M4A, WAV or FLAC audio. Folder playback is top-level only, in filename order unless shuffle is enabled. M3U/M3U8 playlists may include subdirectories and establish the source order; use relative paths from the playlist's folder and forward slashes. For `Station/playlist.m3u8`, an example is:

```text
#EXTM3U
#EXTINF:-1,First track
song.mp3
albums/Second track.flac
```

Upload both tracks to those locations under `Station`. Do not use Windows absolute paths, EC2 host paths or remote HTTP streams. The application validates playlist entries when it starts.

### Start the Caster on EC2

Choose one source:

```bash
# Broadcast files directly in the media directory.
sudo openwave-start-caster
# Broadcast a folder, specific playlist or single file instead.
sudo openwave-start-caster 'Station'
sudo openwave-start-caster 'Station/playlist.m3u8'
sudo openwave-start-caster 'song.mp3'
```

The helper saves the source, enables the service, and starts the Caster. It pulls the configured image through `openwave-pull-image`, advertises the current public IP or optional Caster DNS hostname, and registers with the local Discovery URL using the configured `discovery_local_port`. Registration refreshes every 12 seconds. In the default Terraform configuration, repeat is enabled and shuffle is disabled. Change `caster_display_name`, `enable_caster_repeat` and `enable_caster_shuffle` in `terraform.tfvars` before deployment; bootstrap configuration changes may replace EC2.

| Command (on EC2) | Purpose |
| --- | --- |
| `sudo openwave-start-caster` | Select the media root, enable at boot and start continuous RECAST by default. |
| `sudo openwave-start-caster 'Station/playlist.m3u8'` | Start or switch to that relative playlist. |
| `sudo systemctl status openwave-caster` | Inspect service status. |
| `sudo systemctl is-enabled openwave-caster` | Check boot startup. |
| `sudo journalctl -u openwave-caster -f` | Follow track, station invitation, registration and network logs. |
| `sudo journalctl -u openwave-caster -n 100 --no-pager` | Show recent errors or prior activity. |
| `sudo cat /etc/openwave/caster.source` | Read saved container source path (not the signing key). |
| `curl -s http://127.0.0.1:5080/stations` | Check local Discovery for the station with role `caster`; adjust port if configured differently. |
| `sudo systemctl restart openwave-caster` | Reload the saved source after media updates and pull the configured image. |
| `sudo openwave-stop-caster` | Stop and disable Caster, removing only the saved source selection. |
| `sudo ls -ld /var/lib/openwave/caster-data` | Check private identity directory ownership and permissions without displaying key material. |
| `sudo ls -l '/var/lib/openwave/caster-data/OpenWave P2P Radio/headless-caster-identity.txt'` | Check identity file existence and permissions without displaying key material. |
| `sudo ss -lunp` | Verify the configured Caster UDP listener (default 43120). |

Copy the `Station invite` from the logs into another Tuner, or find it through Discover using the HTTPS URL or the private SSH tunnel. Confirm that audio actually plays. The SSH tunnel carries only the directory HTTP requests; Caster audio needs the reachable UDP endpoint and appropriate `caster_allowed_cidrs`. Do not assume a directory listing proves reachability.

### Lifecycle, data, and capacity

After explicit startup, the service is enabled at boot and restarts on failure. With repeat disabled, a successful end of the playlist stays stopped until the next explicit start or enabled boot. Use `sudo openwave-stop-caster` to disable it. Graceful shutdown withdraws the directory lease best-effort; otherwise the lease expires normally. The container uses its built-in non-root account and needs no host FFmpeg package.

| EC2 location | Purpose |
| --- | --- |
| `/var/lib/openwave/caster-media` | Uploaded audio and playlists; container `/music` (read-only). |
| `/etc/openwave/caster.source` | Saved source, removed by the stop helper. |
| `/var/lib/openwave/caster-data` | Private, persistent identity data; container `/data` (read-write, non-root UID, mode 0700). |
| `/var/lib/openwave/caster-data/OpenWave P2P Radio/headless-caster-identity.txt` | Private station signing key. Never print it, include it in invitations, or store it with music. |

Media and both Caster and Relay signing identities survive container removal and EC2 stop/start, but not replacement or destruction of the root disk. Keep secure backups of both private identity directories. Verify disk usage with `df -h` and `sudo docker system df` before uploading a large collection. The 8 GiB default is a minimal test disk; consider a larger `root_volume_gb` and possibly `t4g.small` if CPU credits or memory become constrained while encoding audio. Larger disks and instances cost more. See [Backup and Restoration on AWS](AWS-BACKUP-RESTORE.md) for the backup procedure.

## Private GHCR image authentication

The EC2 image-pull helper retrieves private image credentials from an existing SSM Parameter Store Standard `SecureString` at image-pull time, using the EC2 IAM instance role. The GHCR token is not stored in Terraform state or user data.

Create the parameter in region `eu-west-3` (or the actual deployment region):

| Setting | Value |
| --- | --- |
| Parameter name | `/openwave/ghcr/token` |
| Type | `SecureString` |
| Tier | Standard |
| Encryption | AWS-managed `alias/aws/ssm` |
| Value | GitHub classic personal access token with `read:packages` and access to the private packages. |

Set `ghcr_username` and `ghcr_token_ssm_parameter` in the Git-ignored `Terraform/terraform.tfvars` as shown in the [Important Configuration Reference](#important-configuration-reference). Keep the token itself in SSM Parameter Store.

| Command (on EC2) | Purpose |
| --- | --- |
| `aws sts get-caller-identity` | Verify EC2 can use its IAM role (AWS CLI must be available). |
| `aws ssm get-parameter --region eu-west-3 --name /openwave/ghcr/token --query "Parameter.Name" --output text` | Check parameter access without printing its secret value. |
| `sudo /usr/local/bin/openwave-pull-image ghcr.io/stevenjdh/openwave-discovery:main` | Test the authenticated Discovery image pull. |
| `sudo /usr/local/bin/openwave-pull-image ghcr.io/stevenjdh/openwave-relay:main` | Test the authenticated Relay image pull. |
| `sudo /usr/local/bin/openwave-pull-image ghcr.io/stevenjdh/openwave-caster:main` | Test the authenticated Caster image pull (does not start a broadcast). |
| `sudo systemctl restart openwave-discovery` | Retry the Discovery service, including image retrieval. |

The helper authenticates to GHCR with a temporary Docker configuration and deletes it after the pull. Never run AWS CLI commands that expose the decrypted token in terminal output or logs. For public packages, set both GHCR configuration values to empty strings and review the Terraform plan before applying.

See [Optional Private GHCR Images](../README.md#optional-private-ghcr-images) for setup requirements.

## Daily testing workflow

| Stage | Recommended actions |
| --- | --- |
| Start testing | Start the stopped EC2 instance. Query its current public IP if SSH is required. Allow DNS updater to refresh records. |
| Check backend | `sudo systemctl status openwave-discovery`; check Relay/Caster status if previously started; test `/health`. |
| Start broadcasting | For desktop/Relay tests, start LIVE or RECAST using the configured upstream mode. Set reverse uplink environment variables only when that mode is enabled. For EC2 RECAST, upload media first and run `sudo openwave-start-caster` with the selected source. |
| Observe connection | Follow `sudo journalctl -u openwave-relay -f` for Relay operation, or `sudo journalctl -u openwave-caster -f` for headless RECAST. Confirm station registration and test audio from a Tuner. |
| Browse stations | Use the public Discovery URL in OpenWave Discover, or SSH tunnel to private Discovery. |
| Finish testing | To prevent Caster or Relay resuming on the next boot, run `sudo openwave-stop-caster` or `sudo openwave-stop-relay` as appropriate. Both retain their private identities. Stop EC2 in AWS Console or with AWS CLI; no need to destroy it. |
| Check charges | Open [Cost Explorer](https://console.aws.amazon.com/costmanagement/home#/cost-explorer); inspect EC2-Instances, EC2-Other/EBS, VPC/public IPv4 and Route 53 charges. |

### Common symptoms at a glance

| Symptom | Most likely next check |
| --- | --- |
| SSH refuses `.pem` because permissions are too open | Run the Windows permission helper and inspect the ACL with `icacls $key`. |
| SSH host authenticity prompt | Verify EC2 ED25519 fingerprint before accepting it. |
| SSH fails after instance restart | Get the new public IP; allow Route 53 updater to catch up. |
| `openwave-discovery.service could not be found` | Check `cloud-init status --long` and bootstrap log for an early failure. |
| Bootstrap errors mention `curl-minimal` / `curl` conflict | See [Bootstrap Package Conflict](#bootstrap-package-conflict-curl-and-curl-minimal). |
| Discovery `/` returns 404 | Expected: use `/health` or `/stations`. |
| Discovery `/stations` returns `[]` | The API works, but no valid recent announcements are registered. |
| Private GHCR pull fails | Check EC2 role, SSM parameter name/region and GitHub token package permissions. |
| Relay runs but cannot connect | Inspect Relay logs, Caster environment variables (reverse uplink only) and inbound rules for the configured Relay UDP port (default 43122). |
| Relay connected but missing from directory | Check `enable_relay_discovery_registration`, Relay logs and `/stations`. |
| Relay cannot write publisher identity or fingerprint changes after restart | Check `/var/lib/openwave/relay-data`, the `/data` mount, `XDG_DATA_HOME`, image UID and key ownership/permissions. A missing key before verified audio and registration is normal. Never make the key world-readable. |
| Caster inactive after provisioning | Expected; upload media and run `sudo openwave-start-caster` with a valid source. |
| Caster reports no supported audio or invalid playlist | Check relative paths, uploaded files, selected folder, group readability and `journalctl -u openwave-caster`. |
| Caster cannot write station identity | Check ownership/mode of `/var/lib/openwave/caster-data` and the image's configured non-root UID; never make the key world-readable. |
| Caster registered but Tuner cannot connect | Check current Caster IP/DNS, `enable_caster_udp`, `caster_allowed_cidrs`, configured UDP port and the Tuner's public IP. |
| Disk full during music upload/image pull | Inspect `df -h`, `du -sh /var/lib/openwave/caster-media` and `sudo docker system df`; increase `root_volume_gb` only after reviewing costs and replacement risk. |
| `terraform apply` wants to replace EC2 | Inspect `user_data_replace_on_change` and the bootstrap/user-data diff. |

## Official references and pricing notes

- [Amazon EC2 instance lifecycle and stopped-instance charging](https://docs.aws.amazon.com/AWSEC2/latest/UserGuide/ec2-instance-lifecycle.html)
- [Amazon EC2 public IPv4 changes on stop/start](https://docs.aws.amazon.com/AWSEC2/latest/UserGuide/how-ec2-instance-stop-start-works.html)
- [Amazon EC2 On-Demand pricing](https://aws.amazon.com/ec2/pricing/on-demand/)
- [Amazon VPC pricing](https://aws.amazon.com/vpc/pricing/)
- [Paris t4g.micro indicative rate (third party)](https://aws-pricing.com/t4g.micro.html)
- [Amazon EBS pricing](https://aws.amazon.com/ebs/pricing/)
- [Amazon Route 53 pricing](https://aws.amazon.com/route53/pricing/)
- [AWS Systems Manager Parameter Store pricing](https://aws.amazon.com/systems-manager/pricing/)
- [Microsoft icacls reference](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/icacls)
- [OpenSSH key-based authentication for Windows](https://learn.microsoft.com/en-us/windows-server/administration/openssh/openssh_keymanagement)
- [AWS Cost Explorer](https://console.aws.amazon.com/costmanagement/home#/cost-explorer)
- [Paris gp3 indicative rate (third party)](https://aws-pricing.com/eu-west-3.html)

Check the [AWS Pricing Calculator](https://calculator.aws/) for current regional rates and the AWS billing console for actual charges. The documentation here describes the deployment commands and configuration, not a guarantee of uptime, reachability or production security.
