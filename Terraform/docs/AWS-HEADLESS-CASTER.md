# Headless Caster Deployment on AWS

This guide describes AWS-specific configuration and operation of the headless Caster using Terraform. The Caster broadcasts uploaded audio files, folders, or playlists as RECAST streams without requiring a separate Relay for direct listening. See [OpenWave Caster](../../docs/HEADLESS-CASTER.md) and [Audio Files and Recording](../../docs/AUDIO-FILE-FORMATS.md) for general operation, supported formats, and source behavior.

## Deployment configuration

Configure the headless Caster in `terraform.tfvars` before following the [Terraform Deployment Instructions](../README.md):

```hcl
enable_caster_udp     = true
caster_port           = 43120
caster_display_name   = "OpenWave AWS Caster"
enable_caster_repeat  = true
enable_caster_shuffle = false
```

The AWS security group must allow inbound UDP traffic on `caster_port` from the intended listeners. An empty `caster_allowed_cidrs` list inherits `ssh_allowed_cidr`, which may exclude devices on other networks. Use the narrowest practical CIDR ranges. The `caster_image` variable selects the container image, and `caster_max_children` controls the maximum number of downstream peers. The service and startup helpers are installed during bootstrap, but the service starts only after media is uploaded and startup is requested explicitly.

## Upload audio over SSH

The upload directory is `/var/lib/openwave/caster-media`, owned by `ec2-user`. The container mounts this directory read-only at `/music` and receives the SSH user's supplementary group to allow access to the media. Only upload audio authorized for broadcasting. Stop the Caster before changing active files or playlists.

From the local `Terraform` directory, obtain the SSH key path, instance address, and media directory. After EC2 stop/start, confirm the current public IPv4 address in the EC2 console or with the AWS CLI and update the `ip` value if necessary, as Terraform outputs may be stale. The following Bash commands illustrate uploading a single file or a complete folder:

```bash
key=$(terraform output -raw ssh_private_key_path)
ip=$(terraform output -raw public_ip)
media=$(terraform output -raw caster_media_directory)

# Upload an individual audio file.
scp -i "$key" '/path/to/song.mp3' "ec2-user@${ip}:$media/"

# Or upload a complete folder, including its playlist and tracks.
scp -i "$key" -r '/path/to/Station' "ec2-user@${ip}:$media/"
```

An SFTP client can also be used with the same SSH key and destination. No additional inbound port is required for SFTP. On native Windows, see [Windows SSH Private Key Permissions](SSH-KEY-WINDOWS.md) if OpenSSH rejects the key. On EC2, ensure the uploaded files are readable and directories are traversable by the `ec2-user` group:

```bash
ls -lah /var/lib/openwave/caster-media
chmod -R g+rX /var/lib/openwave/caster-media
```

Folder playback includes supported audio files directly within the selected directory. For custom ordering or tracks in subdirectories, use an M3U or UTF-8 M3U8 playlist with relative paths and forward slashes so that the files remain accessible inside the container. For example, an uploaded `Station/playlist.m3u8` can contain the following entries:

```text
#EXTM3U
#EXTINF:-1,First track
song.mp3
albums/Second track.flac
```

Both audio files must exist at the corresponding paths under `Station`. See [Audio Files and Recording](../../docs/AUDIO-FILE-FORMATS.md) for format and playlist requirements.

## Start broadcasting

On EC2, select one of the following commands according to the uploaded media source:

```bash
# Supported audio files directly in the media directory.
sudo openwave-start-caster

# A subfolder, playlist, or individual file within the media directory.
sudo openwave-start-caster 'Station'
sudo openwave-start-caster 'Station/playlist.m3u8'
sudo openwave-start-caster 'song.mp3'
```

The helper validates the selected source, saves the container path in `/etc/openwave/caster.source`, enables the systemd service, and starts the configured container. The selected source must exist within the upload directory. A missing or unsupported source, empty folder, or path outside the upload directory is rejected. The service pulls the configured Caster image using the deployment's GHCR configuration and applies the station name, port, repeat, shuffle, and peer limits from Terraform.

## Verify connectivity

Inspect the service status and logs on EC2:

```bash
sudo systemctl status openwave-caster
sudo journalctl -u openwave-caster -f
```

Copy the station invitation from the logs into Tuner or find the station through Discover. The Caster registers with the local Discovery service using `discovery_local_port`, which defaults to `5080` for this Terraform deployment. To inspect the directory directly on EC2, use the following command with the configured port:

```bash
curl -s http://127.0.0.1:5080/stations
```

Confirm audio playback from a remote Tuner, as directory registration alone does not establish UDP reachability. The `caster_host` and `caster_port` Terraform outputs identify the configured advertised endpoint. Without DNS, an IP address output may be stale after EC2 stop/start. Verify the current public address or the optional Caster DNS record after address changes. See [Service Visibility Modes](../README.md#service-visibility-modes) for public and private Discovery access.

## Manage the service

To restart the same saved source without changing the selection, use the systemd restart command:

```bash
sudo systemctl restart openwave-caster
```

To stop broadcasting and disable automatic startup at boot, use the following command. Stop the service before updating active media, then select the desired source again after the upload is complete:

```bash
sudo openwave-stop-caster
```

The start helper enables the service at boot and saves the source selection. The service restarts on failure except for invalid command-line configuration. When repeat is disabled, successful completion of the playlist leaves the service stopped until an explicit start or the next enabled boot. The stop helper removes the saved source selection without deleting media or the station identity. Directory registration is withdrawn on a normal stop where possible, or expires automatically.

## Data preservation and capacity

The persistent station signing identity is stored at `/var/lib/openwave/caster-data/OpenWave P2P Radio/headless-caster-identity.txt`. The identity directory is mounted at `/data`, is separate from uploaded media, and is prepared at first start with the container's non-root UID and mode `0700`. Do not upload into the identity directory or expose it over SFTP. Back up the private signing identity and media securely to preserve the station across instance replacement. Both directories survive container removal and EC2 stop/start, but are deleted with the root EBS volume when the instance is replaced or destroyed. Restore the signing identity with appropriate ownership and permissions before starting the Caster on a replacement instance. See [Backup and Restoration on AWS](AWS-BACKUP-RESTORE.md) for data preservation and recovery procedures.

The default 8 GiB root volume and `t4g.micro` instance may be insufficient for larger music collections, container images, or concurrent audio encoding. Monitor disk usage, CPU credits, and memory, and consider increasing `root_volume_gb` or selecting a larger ARM64 instance type such as `t4g.small` when required. Larger AWS resources incur additional charges. The following commands help inspect storage usage on EC2:

```bash
df -h /var/lib/openwave/caster-media
du -sh /var/lib/openwave/caster-media
sudo docker system df
```
