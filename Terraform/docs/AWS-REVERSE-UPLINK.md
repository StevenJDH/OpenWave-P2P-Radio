# Reverse Uplink Deployment on AWS

This guide describes the AWS-specific configuration and deployment requirements for reverse uplink using Terraform. See the [Reverse Uplink Guide](../../docs/REVERSE-UPLINK.md) for general operation, Caster configuration, and connectivity requirements.

## Deployment configuration

Enable reverse uplink in `terraform.tfvars`:

```hcl
enable_relay_udp                    = true
enable_relay_reverse_uplink         = true
enable_relay_discovery_registration = true
relay_port                          = 43122
```

The `enable_relay_reverse_uplink` variable defaults to `false` for standard Relay-to-Caster operation. When enabled, the generated `openwave-run-relay` helper starts the Relay with `--accept-uplink`. The same UDP port is used for incoming broadcasts and downstream listeners without requiring an additional container or service. The `relay_image` variable must reference a container image that supports reverse uplink.

## Network access

The AWS security group must allow inbound UDP traffic on `relay_port` from the Caster and intended listeners. An empty `relay_allowed_cidrs` list inherits `ssh_allowed_cidr`, which may exclude devices on other networks. Use the narrowest practical CIDR ranges. Allowing `0.0.0.0/0` makes the Relay publicly accessible and exposes it to unsolicited UDP traffic.

## Deployment and activation

1. Run `terraform plan` and review the proposed infrastructure changes before running `terraform apply`.
2. Connect to the EC2 instance using SSH and start the Relay with the complete station invitation:

   ```bash
   sudo openwave-start-relay 'openwave://join/...'
   ```

3. Configure the Caster for reverse uplink using the public DNS name or IPv4 address of the EC2 instance and the configured Relay port.
4. Start broadcasting and monitor the Relay logs to verify the connection:

   ```bash
   sudo journalctl -u openwave-relay -f
   ```

Changing the Relay operating mode triggers EC2 instance replacement because `user_data_replace_on_change = true` is configured. The public IPv4 address may change, and the locally stored station invitation is lost. Review DNS and certificate requirements before applying changes. See [Backup and Restoration on AWS](AWS-BACKUP-RESTORE.md) for data preservation and recovery procedures.

## Station discovery

The optional `enable_relay_discovery_registration` variable enables Relay registration with the OpenWave Discovery service. The Terraform deployment uses port `5080` by default for local access to Discovery through the `discovery_local_port` variable, rather than the standalone application default of `5000`. Remote listeners can discover registered Relay endpoints when `enable_public_discovery` is enabled or the directory is accessible through a private connection. Enabling Relay registration alone does not make the directory publicly accessible. Successful directory registration does not guarantee network reachability, so verify audio playback from a remote Tuner to confirm that the Relay is accessible.