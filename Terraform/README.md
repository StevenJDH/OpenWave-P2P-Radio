# OpenWave P2P Radio :: AWS Low-cost Terraform Test Setup

![Maintenance](https://img.shields.io/badge/yes-4FCA21?label=maintained&style=flat)
![GitHub](https://img.shields.io/github/license/StevenJDH/OpenWave-P2P-Radio)

This reusable Terraform project provides a low-cost AWS environment for testing OpenWave P2P Radio. It deploys an ARM64 EC2 instance running Amazon Linux 2023 within an existing default VPC and subnet. OpenWave Discovery starts automatically, while the headless Caster and Relay can be started as needed. Discovery can be accessed privately through an SSH tunnel or made publicly available over HTTPS. The deployment uses minimal AWS infrastructure to keep costs low.

[![Buy me a coffee](https://img.shields.io/static/v1?label=Buy%20me%20a&message=coffee&color=important&style=flat&logo=buy-me-a-coffee&logoColor=white)](https://www.buymeacoffee.com/stevenjdh)

## Features

* Cost-efficient `t4g.micro` EC2 instance running Amazon Linux 2023 ARM64.
* Deploys within the existing default VPC with an automatically assigned public IPv4 address.
* 8 GiB encrypted gp3 EBS volume.
* Automatically generates a SSH key pair for secure instance access.
* Optional public HTTPS through the standard Caddy with automatic, free TLS certificate management.
* Automatic DNS updates using a systemd timer and restricted IAM permissions, without static AWS credentials.
* Integrates with an existing Route 53 hosted zone for headless services.
* Headless Relay with optional directory registration and authenticated reverse uplink support.
* Headless Caster for unattended broadcasting of audio files and playlists.
* Private Discovery via SSH or public HTTPS via Caddy with explicitly trusted client-IP forwarding.
* Built-in Discovery request limits for protection against excessive traffic.
* Optional private GHCR image pulls using an existing SSM SecureString and narrowly scoped EC2 IAM permissions.
* No Elastic IP, load balancer, NAT gateway, new hosted zone, or additional paid rate-limiting service required.

## Usage

The following steps are used to prepare and deploy the Terraform project to AWS.

### Deploy the infrastructure

1. Copy `terraform.tfvars.example` to `terraform.tfvars` in the `Terraform` directory. Configure the AWS region, `ssh_allowed_cidr`, and the required service settings. Review [Service Visibility Modes](#service-visibility-modes) and [Inputs](#inputs) before deployment. For private container images, configure [GHCR Authentication](#optional-private-ghcr-images). Ensure `relay_allowed_cidrs` and `caster_allowed_cidrs` permit the required UDP connections for the services in use. Empty lists inherit `ssh_allowed_cidr`.
2. For a standard Discovery and Relay deployment, use the following Relay settings. Set `enable_relay_reverse_uplink = true` when the Caster must initiate the connection to the Relay. For broadcasting from EC2, ensure `enable_caster_udp = true`.

   ```hcl
   enable_relay_udp                    = true
   enable_relay_reverse_uplink         = false
   enable_relay_discovery_registration = true
   ```

3. From the `Terraform` directory, initialize Terraform, review the plan, and apply it:

   ```bash
   terraform init
   terraform plan -out terraform.tfplan
   terraform apply terraform.tfplan
   ```

4. Retrieve and execute the generated SSH command after the instance is ready:

   ```bash
   terraform output -raw ssh_command
   ```

   See [Windows SSH Private Key Permissions](docs/SSH-KEY-WINDOWS.md) for notes regarding Windows-specific permission handling. Allow the EC2 bootstrap to finish installing the services before starting Caster or Relay.

### Relay an existing station

1. Obtain the complete station invitation from the upstream Caster and start the Relay on EC2:

   ```bash
   sudo openwave-start-relay 'openwave://join/PASTE_FULL_INVITATION'
   ```

2. In standard mode, the Relay connects to the upstream station. In reverse uplink mode, configure the external Caster to connect to the AWS Relay before broadcasting. Follow the [AWS Reverse Uplink Guide](docs/AWS-REVERSE-UPLINK.md) for this configuration.
3. Monitor the Relay logs and copy the generated Relay invitation into Tuner to verify audio playback:

   ```bash
   sudo journalctl -u openwave-relay -f
   ```

To stop the Relay and disable startup at boot, run `sudo openwave-stop-relay` on EC2. See [OpenWave Relay](../docs/HEADLESS-RELAY.md) for general operation.

### Broadcast from the headless Caster

1. Upload supported audio files or playlists over SSH to `/var/lib/openwave/caster-media`. See [Headless Caster Deployment on AWS](docs/AWS-HEADLESS-CASTER.md) for upload commands, permissions, and source configuration.
2. Start the Caster on EC2 and monitor the logs:

   ```bash
   sudo openwave-start-caster
   sudo journalctl -u openwave-caster -f
   ```

3. Copy the station invitation from the logs into Tuner and verify audio playback. A specific file, folder, or playlist can also be selected when starting the Caster, as described in the AWS guide.

To stop the Caster and disable startup at boot, run `sudo openwave-stop-caster` on EC2.

### Access Discovery

Discovery is private by default. From a separate local terminal, retrieve the SSH tunnel command and execute it, keeping the tunnel open while using the directory. Retrieve the private directory URL for use in Discover:

```bash
terraform output -raw discovery_tunnel_command
terraform output -raw discovery_private_url
```

For a public deployment, enable public Discovery and Route 53 DNS as described under [Service Visibility Modes](#service-visibility-modes). Retrieve the HTTPS directory URL using `terraform output -raw discovery_public_url`. Enter the applicable directory URL in Discover to browse registered stations. Caster registers with the local directory automatically, and Relay registration is enabled by default. Verify audio playback separately because directory registration does not guarantee UDP reachability. See [OpenWave Discovery](../docs/DISCOVERY.md) for general directory operation.

### Data preservation and cleanup

Caster media and private signing identities are stored on the encrypted root EBS volume. These files survive container removal and EC2 stop/start, but the root volume is deleted when the instance is replaced or destroyed. Changes to EC2 bootstrap settings can trigger instance replacement. Back up the media and both signing identities securely, restore the required data before restarting services, and verify DNS and network access after replacement. The identity directories are available through the following outputs:

```bash
terraform output -raw caster_identity_directory
terraform output -raw relay_identity_directory
```

Keep the identity directories private and separate from uploaded media. The Relay publisher signing identity is stored at `/var/lib/openwave/relay-data/OpenWave P2P Radio/headless-relay-publisher-identity.txt`. The identity directory is created with the container's non-root UID and mode `0700`. Stopping the Relay removes its saved upstream invitation, but not its signing identity. Protect the local SSH private key, Terraform state files, state backups, and saved plan files because they can contain sensitive material. The generated SSH private key is stored in Terraform state. Do not commit these files to version control.

When testing is complete, review and remove the provisioned resources with `terraform destroy` to avoid ongoing infrastructure charges. Back up any data that must be retained before confirming destruction. See [Backup and Restoration on AWS](docs/AWS-BACKUP-RESTORE.md) for procedures to preserve and restore media and private signing identities.

## Optional private GHCR images

Public Discovery, Caster, and Relay images on GHCR do not require credentials. For private images, create an AWS Systems Manager Parameter Store Standard SecureString in the same AWS region as the EC2 instance, using the AWS-managed `aws/ssm` key. Store a GitHub personal access token (classic) with `read:packages` permission and access to the required packages. Set the following values in the Git-ignored `terraform.tfvars`:

```hcl
ghcr_username            = "GitHubUser"
ghcr_token_ssm_parameter = "/openwave/ghcr/token"
```

Leave both values empty for anonymous pulls. The EC2 IAM role receives `ssm:GetParameter` permission for the specified parameter only. The instance retrieves the token at image pull time and uses a temporary Docker configuration that is deleted after the pull. The token is not read by Terraform, interpolated into EC2 user data, or stored in Terraform state. Caddy uses an unauthenticated pull. Customer-managed KMS keys require additional decrypt permissions and are not part of this setup.

Keep the token out of the repository and shell history. Missing or unauthorized parameters prevent private image pulls. Inspect the affected service logs using `journalctl -u openwave-discovery`, `journalctl -u openwave-relay`, or `journalctl -u openwave-caster`. Token rotation takes effect on the next image pull.

## Service visibility modes

The following configurations determine how Discovery is accessed and which addresses are advertised by Caster and Relay.

| Configuration | Discovery | Relay | Caster |
| --- | --- | --- | --- |
| `enable_public_discovery=false`, `enable_route53_dns=false` | Private HTTP via SSH tunnel. | EC2 public IPv4 address. | EC2 public IPv4 address. |
| `enable_public_discovery=false`, `enable_route53_dns=true` | Private HTTP via SSH tunnel. | Relay DNS hostname if enabled, otherwise public IPv4 address. | Caster DNS hostname if enabled, otherwise public IPv4 address. |
| `enable_public_discovery=true`, `enable_route53_dns=true` | Public HTTPS through Caddy, with optional SSH tunnel. | Relay DNS hostname if enabled, otherwise public IPv4 address. | Caster DNS hostname if enabled, otherwise public IPv4 address. |

Public Discovery requires `enable_route53_dns = true` and an existing public Route 53 hosted zone. Terraform manages the relevant A records, not the zone or domain. The `enable_relay_dns` and `enable_caster_dns` variables operate independently of public Discovery when Route 53 is enabled. The advertised UDP endpoints must remain reachable through their respective security group rules, regardless of directory visibility.

The Discovery container is bound to the EC2 loopback interface on `discovery_local_port`, which defaults to `5080` for this Terraform deployment. In public mode, Caddy exposes HTTPS over TCP 443 and uses TCP 80/443 for certificate management. Discovery is automatically configured to trust the reverse proxy for client IP forwarding. The standard Caddy image does not include third-party rate-limiting modules. See [OpenWave Discovery](../docs/DISCOVERY.md) for trusted proxy configuration and request limits.

## Additional documentation

See the [Terraform Documentation](docs/) for deployment guides, operational references, and troubleshooting procedures. General application guides and shared references are available in the [Project Documentation](../docs/).

<!-- BEGIN_TF_DOCS -->
## Requirements

| Name | Version |
|------|---------|
| <a name="requirement_terraform"></a> [terraform](#requirement\_terraform) | >= 1.10.0 |
| <a name="requirement_aws"></a> [aws](#requirement\_aws) | ~> 6.73 |
| <a name="requirement_local"></a> [local](#requirement\_local) | ~> 2.5 |
| <a name="requirement_tls"></a> [tls](#requirement\_tls) | ~> 4.0 |

## Providers

| Name | Version |
|------|---------|
| <a name="provider_aws"></a> [aws](#provider\_aws) | 6.73.0 |
| <a name="provider_local"></a> [local](#provider\_local) | 2.9.1 |
| <a name="provider_terraform"></a> [terraform](#provider\_terraform) | n/a |
| <a name="provider_tls"></a> [tls](#provider\_tls) | 4.4.2 |

## Modules

No modules.

## Resources

| Name | Type |
|------|------|
| [aws_iam_instance_profile.dns_updater](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/iam_instance_profile) | resource |
| [aws_iam_role.dns_updater](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/iam_role) | resource |
| [aws_iam_role_policy.dns_updater](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/iam_role_policy) | resource |
| [aws_iam_role_policy.ghcr_token](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/iam_role_policy) | resource |
| [aws_instance.openwave](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/instance) | resource |
| [aws_key_pair.openwave](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/key_pair) | resource |
| [aws_route53_record.caster](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/route53_record) | resource |
| [aws_route53_record.discovery](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/route53_record) | resource |
| [aws_route53_record.relay](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/route53_record) | resource |
| [aws_security_group.openwave](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/security_group) | resource |
| [aws_vpc_security_group_egress_rule.outbound](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/vpc_security_group_egress_rule) | resource |
| [aws_vpc_security_group_ingress_rule.caddy_http](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/vpc_security_group_ingress_rule) | resource |
| [aws_vpc_security_group_ingress_rule.caddy_https](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/vpc_security_group_ingress_rule) | resource |
| [aws_vpc_security_group_ingress_rule.caster](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/vpc_security_group_ingress_rule) | resource |
| [aws_vpc_security_group_ingress_rule.relay](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/vpc_security_group_ingress_rule) | resource |
| [aws_vpc_security_group_ingress_rule.ssh](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/resources/vpc_security_group_ingress_rule) | resource |
| [local_sensitive_file.ssh_private_key](https://registry.terraform.io/providers/hashicorp/local/latest/docs/resources/sensitive_file) | resource |
| [terraform_data.windows_ssh_private_key_acl](https://registry.terraform.io/providers/hashicorp/terraform/latest/docs/resources/data) | resource |
| [tls_private_key.ssh](https://registry.terraform.io/providers/hashicorp/tls/latest/docs/resources/private_key) | resource |
| [aws_caller_identity.current](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/data-sources/caller_identity) | data source |
| [aws_iam_policy_document.dns_updater](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/data-sources/iam_policy_document) | data source |
| [aws_iam_policy_document.ec2_trust](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/data-sources/iam_policy_document) | data source |
| [aws_iam_policy_document.ghcr_token](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/data-sources/iam_policy_document) | data source |
| [aws_partition.current](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/data-sources/partition) | data source |
| [aws_route53_zone.existing](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/data-sources/route53_zone) | data source |
| [aws_ssm_parameter.al2023_arm64](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/data-sources/ssm_parameter) | data source |
| [aws_subnets.default](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/data-sources/subnets) | data source |
| [aws_vpc.default](https://registry.terraform.io/providers/hashicorp/aws/latest/docs/data-sources/vpc) | data source |

## Inputs

| Name | Description | Type | Default | Required |
|------|-------------|------|---------|:--------:|
| <a name="input_aws_region"></a> [aws\_region](#input\_aws\_region) | AWS deployment region. | `string` | `"eu-west-3"` | no |
| <a name="input_caddy_image"></a> [caddy\_image](#input\_caddy\_image) | Standard unmodified Caddy image (no third-party rate-limit module). | `string` | `"caddy:2.11.9-alpine"` | no |
| <a name="input_caster_allowed_cidrs"></a> [caster\_allowed\_cidrs](#input\_caster\_allowed\_cidrs) | Caster UDP listeners' public IPv4 CIDRs. An empty list (`[]`) inherits ssh\_allowed\_cidr. | `list(string)` | `[]` | no |
| <a name="input_caster_display_name"></a> [caster\_display\_name](#input\_caster\_display\_name) | Name of the headless Caster station. | `string` | `"OpenWave AWS Caster"` | no |
| <a name="input_caster_image"></a> [caster\_image](#input\_caster\_image) | Multi-platform Caster image from the same OpenWave release as Discovery. | `string` | `"ghcr.io/stevenjdh/openwave-caster:main"` | no |
| <a name="input_caster_max_children"></a> [caster\_max\_children](#input\_caster\_max\_children) | Maximum downstream peers for OpenWave Caster. Range: 1-128. | `number` | `3` | no |
| <a name="input_caster_port"></a> [caster\_port](#input\_caster\_port) | UDP port used by OpenWave Caster. | `number` | `43120` | no |
| <a name="input_caster_subdomain"></a> [caster\_subdomain](#input\_caster\_subdomain) | Single DNS label, e.g. caster for caster.example.com. | `string` | `"caster"` | no |
| <a name="input_discovery_image"></a> [discovery\_image](#input\_discovery\_image) | Multi-platform Discovery image. The `:main` tag is published by the OpenWave artifacts-only workflow. | `string` | `"ghcr.io/stevenjdh/openwave-discovery:main"` | no |
| <a name="input_discovery_local_port"></a> [discovery\_local\_port](#input\_discovery\_local\_port) | Port used for loopback HTTP Discovery and the SSH tunnel. | `number` | `5080` | no |
| <a name="input_discovery_subdomain"></a> [discovery\_subdomain](#input\_discovery\_subdomain) | Single DNS label, e.g. discovery for discovery.example.com. | `string` | `"discovery"` | no |
| <a name="input_dns_ttl"></a> [dns\_ttl](#input\_dns\_ttl) | TTL of the Route 53 A records (seconds). | `number` | `60` | no |
| <a name="input_dns_update_interval_minutes"></a> [dns\_update\_interval\_minutes](#input\_dns\_update\_interval\_minutes) | How often the instance checks whether its A records need updating. | `number` | `5` | no |
| <a name="input_enable_caster_dns"></a> [enable\_caster\_dns](#input\_enable\_caster\_dns) | Publish a separate Caster A record when enable\_route53\_dns is true. | `bool` | `true` | no |
| <a name="input_enable_caster_repeat"></a> [enable\_caster\_repeat](#input\_enable\_caster\_repeat) | Repeat the selected Caster source continuously. | `bool` | `true` | no |
| <a name="input_enable_caster_shuffle"></a> [enable\_caster\_shuffle](#input\_enable\_caster\_shuffle) | Shuffle the Caster playlist on each pass. | `bool` | `false` | no |
| <a name="input_enable_caster_udp"></a> [enable\_caster\_udp](#input\_enable\_caster\_udp) | Open the Caster UDP port to allowed client CIDRs. | `bool` | `true` | no |
| <a name="input_enable_dns_updater"></a> [enable\_dns\_updater](#input\_enable\_dns\_updater) | On-host systemd timer updates existing A records after the EC2's auto public IPv4 changes without static AWS credentials. | `bool` | `true` | no |
| <a name="input_enable_public_discovery"></a> [enable\_public\_discovery](#input\_enable\_public\_discovery) | Enable public HTTPS via standard Caddy and Route 53, otherwise, SSH tunnel only. Requires enable\_route53\_dns. | `bool` | `false` | no |
| <a name="input_enable_relay_discovery_registration"></a> [enable\_relay\_discovery\_registration](#input\_enable\_relay\_discovery\_registration) | When true, Relay registers its connected endpoint with this instance's local Discovery service every 12 seconds. | `bool` | `true` | no |
| <a name="input_enable_relay_dns"></a> [enable\_relay\_dns](#input\_enable\_relay\_dns) | Publish a separate Relay A record even when public Discovery is off. Requires enable\_route53\_dns. | `bool` | `true` | no |
| <a name="input_enable_relay_reverse_uplink"></a> [enable\_relay\_reverse\_uplink](#input\_enable\_relay\_reverse\_uplink) | When true, start the Relay in Caster-to-Relay reverse uplink mode (--accept-uplink) rather than connecting outward to the Caster. A station invitation is still required. | `bool` | `false` | no |
| <a name="input_enable_relay_udp"></a> [enable\_relay\_udp](#input\_enable\_relay\_udp) | Open the Relay UDP port to allowed client CIDRs. | `bool` | `true` | no |
| <a name="input_enable_route53_dns"></a> [enable\_route53\_dns](#input\_enable\_route53\_dns) | Manage A records in an existing PUBLIC Route 53 hosted zone without creating a new zone. | `bool` | `false` | no |
| <a name="input_ghcr_token_ssm_parameter"></a> [ghcr\_token\_ssm\_parameter](#input\_ghcr\_token\_ssm\_parameter) | Existing SSM Standard SecureString name containing a GHCR read:packages token. Leave empty for public images. | `string` | `""` | no |
| <a name="input_ghcr_username"></a> [ghcr\_username](#input\_ghcr\_username) | GitHub username for authenticated Caster/Discovery/Relay GHCR pulls. Leave empty for public images. | `string` | `""` | no |
| <a name="input_instance_type"></a> [instance\_type](#input\_instance\_type) | ARM64/Graviton EC2 instance size. | `string` | `"t4g.micro"` | no |
| <a name="input_project_name"></a> [project\_name](#input\_project\_name) | Short identifier used for EC2 and IAM resource names. | `string` | `"openwave-test"` | no |
| <a name="input_relay_allowed_cidrs"></a> [relay\_allowed\_cidrs](#input\_relay\_allowed\_cidrs) | UDP listeners' public IPv4 CIDRs. An empty list (`[]`) inherits ssh\_allowed\_cidr. Avoid 0.0.0.0/0 unless deliberately testing open access. | `list(string)` | `[]` | no |
| <a name="input_relay_display_name"></a> [relay\_display\_name](#input\_relay\_display\_name) | Relay station name in the generated invitation. | `string` | `"OpenWave AWS Relay"` | no |
| <a name="input_relay_image"></a> [relay\_image](#input\_relay\_image) | Multi-platform Relay image from the same OpenWave release as Discovery. | `string` | `"ghcr.io/stevenjdh/openwave-relay:main"` | no |
| <a name="input_relay_max_children"></a> [relay\_max\_children](#input\_relay\_max\_children) | Maximum downstream peers for OpenWave Relay. Range: 1-128. | `number` | `5` | no |
| <a name="input_relay_port"></a> [relay\_port](#input\_relay\_port) | UDP port used by OpenWave Relay. | `number` | `43122` | no |
| <a name="input_relay_subdomain"></a> [relay\_subdomain](#input\_relay\_subdomain) | Single DNS label, e.g. relay for relay.example.com. | `string` | `"relay"` | no |
| <a name="input_root_volume_gb"></a> [root\_volume\_gb](#input\_root\_volume\_gb) | Encrypted gp3 root disk in GiB, with 8 GiB as the minimal default. | `number` | `8` | no |
| <a name="input_route53_zone_name"></a> [route53\_zone\_name](#input\_route53\_zone\_name) | Public hosted zone name, such as example.com. Never hardcode a personal domain in the module. | `string` | `""` | no |
| <a name="input_ssh_allowed_cidr"></a> [ssh\_allowed\_cidr](#input\_ssh\_allowed\_cidr) | Your public IPv4 /32 for SSH, using a restricted CIDR (/24 or narrower). | `string` | n/a | yes |

## Outputs

| Name | Description |
|------|-------------|
| <a name="output_caster_host"></a> [caster\_host](#output\_caster\_host) | Use this DNS hostname (if enabled) or ephemeral IP in Caster invitations |
| <a name="output_caster_identity_directory"></a> [caster\_identity\_directory](#output\_caster\_identity\_directory) | EC2 persistent Caster data directory containing a private signing key |
| <a name="output_caster_media_directory"></a> [caster\_media\_directory](#output\_caster\_media\_directory) | EC2 upload directory for audio and playlists |
| <a name="output_caster_port"></a> [caster\_port](#output\_caster\_port) | n/a |
| <a name="output_discovery_private_url"></a> [discovery\_private\_url](#output\_discovery\_private\_url) | n/a |
| <a name="output_discovery_public_url"></a> [discovery\_public\_url](#output\_discovery\_public\_url) | Public HTTPS URL when enabled, otherwise null |
| <a name="output_discovery_tunnel_command"></a> [discovery\_tunnel\_command](#output\_discovery\_tunnel\_command) | SSH tunnel to private HTTP Discovery |
| <a name="output_dns_updater_enabled"></a> [dns\_updater\_enabled](#output\_dns\_updater\_enabled) | n/a |
| <a name="output_instance_id"></a> [instance\_id](#output\_instance\_id) | EC2 instance ID |
| <a name="output_public_ip"></a> [public\_ip](#output\_public\_ip) | Auto-assigned public IPv4, not an Elastic IP |
| <a name="output_relay_host"></a> [relay\_host](#output\_relay\_host) | Use this DNS hostname (if enabled) or ephemeral IP in Relay invitations |
| <a name="output_relay_identity_directory"></a> [relay\_identity\_directory](#output\_relay\_identity\_directory) | EC2 persistent Relay data directory containing a private publisher signing key |
| <a name="output_relay_port"></a> [relay\_port](#output\_relay\_port) | n/a |
| <a name="output_ssh_command"></a> [ssh\_command](#output\_ssh\_command) | Copy into PowerShell or a shell with OpenSSH |
| <a name="output_ssh_private_key_path"></a> [ssh\_private\_key\_path](#output\_ssh\_private\_key\_path) | Local SSH private key. Keep private, never commit |
<!-- END_TF_DOCS -->

## Disclaimer
OpenWave P2P Radio is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details.

## Contributing
Thanks for your interest in contributing! There are many ways to contribute to this project. Get started [here](https://github.com/StevenJDH/.github/blob/main/docs/CONTRIBUTING.md).

## Do you have any questions?<a id="faq"></a>
Many commonly asked questions are answered in the FAQ:
[https://github.com/StevenJDH/OpenWave-P2P-Radio/wiki/FAQ](https://github.com/StevenJDH/OpenWave-P2P-Radio/wiki/FAQ)

## Want to show your support?<a id="donate"></a>

|Method          | Address                                                                                   |
|---------------:|:------------------------------------------------------------------------------------------|
|PayPal:         | [https://www.paypal.me/stevenjdh](https://www.paypal.me/stevenjdh "Steven's Paypal Page") |
|Cryptocurrency: | [Supported options](https://github.com/StevenJDH/StevenJDH/wiki/Donate-Cryptocurrency)    |
|GitHub:         | [Sponsor @StevenJDH](https://github.com/sponsors/StevenJDH "Sponsor @StevenJDH")          |


// Steven Jenkins De Haro ("StevenJDH" on GitHub)