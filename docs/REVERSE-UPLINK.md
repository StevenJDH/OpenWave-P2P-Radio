# Reverse Caster-to-Relay Uplink

A Relay in normal upstream mode initiates a connection to a reachable Caster or another relay endpoint. Reverse uplink lets the Caster initiate an authenticated outbound UDP connection to a public Relay, which then accepts downstream peer connections. The Caster does not require inbound port forwarding for this particular path, including many CGNAT networks where outbound UDP is allowed. Other direct peers can still connect if reachable. The reverse connection is separate from STUN and does not provide general NAT traversal or encryption.

![Normal and reverse upstream connection initiation compared with the direction of signed media](images/reverse-uplink.svg)

## Relay configuration

Obtain the original station invitation from the Caster. Start a Relay pinned to that station public key:

```bash
./openwave-relay --invite "openwave://join/PASTE-THE-FULL-LINK" \
  --accept-uplink --host relay.example.com --port 43122
```

The Relay waits for the expected Caster and prints a separate station invitation. For local operation, use `127.0.0.1` as the host. For public access, configure the actual public hostname or IPv4 address, publish the UDP port in containers, and allow inbound traffic through the firewall. The invitation is a public trust pin, not a private key. One Relay process uses either normal or reverse upstream mode.

## Desktop Caster configuration

Set the Relay host and port before starting the desktop application. The following Bash example uses a Relay on the same host:

```bash
export OPENWAVE_REVERSE_UPLINK_HOST="127.0.0.1"
export OPENWAVE_REVERSE_UPLINK_PORT="43122"
./openwave-p2p-radio
```

On Windows, set the same variables using `$env:NAME = "value"` in PowerShell or `set NAME=value` in Command Prompt, then run `openwave-p2p-radio.exe` from that shell. On macOS, when using the application bundle, run its executable under `Contents/MacOS/` from the same shell. Omit the host variable to disable reverse uplink. Start LIVE or RECAST normally. Connection health reports Connecting to relay, Relay connected, Reconnecting, or Configuration error. Configured STUN status appears separately, including discovered or advertised mappings. The Caster retries failed uplinks while broadcasting.

## Headless Caster configuration

```bash
./openwave-caster --source /music --repeat \
  --uplink-host relay.example.com --uplink-port 43122
```

See the [Caster Guide](HEADLESS-CASTER.md) for other options. The destination must be reachable over UDP from the Caster.

## Listening and publication

Downstream peers use the Relay invitation rather than a private Caster address. Configure the Relay's optional `--directory` to advertise the Relay endpoint when verified audio is available. The Caster can separately publish an eligible public direct endpoint or a private endpoint to a local directory. A reverse connection does not make the Caster's private endpoint publicly reachable.

The Relay authenticates the source against the invitation and forwards the original signed audio. Its own directory registration is independent of the Caster. See [Networking and Security](NETWORK-SECURITY.md) for trust boundaries and [Terraform Deployment](../Terraform/README.md) for AWS configuration.
