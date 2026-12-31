# OpenWave Link Gateway

[![gh-pages](https://github.com/StevenJDH/OpenWave-P2P-Radio/actions/workflows/gh-pages.yml/badge.svg)](https://github.com/StevenJDH/OpenWave-P2P-Radio/actions/workflows/gh-pages.yml)
[![Website](https://img.shields.io/website?url=https%3A%2F%2Fstevenjdh.github.io%2FOpenWave-P2P-Radio%2F&up_message=operational&down_message=down&style=flat&logo=antennapod&logoColor=%23eaf0ff&label=Link%20Gateway)](https://stevenjdh.github.io/OpenWave-P2P-Radio/)
![Maintenance](https://img.shields.io/badge/yes-4FCA21?label=maintained&style=flat)
![GitHub](https://img.shields.io/github/license/StevenJDH/OpenWave-P2P-Radio)

OpenWave Link Gateway is a free and open-source tool for sharing [OpenWave P2P Radio](../) stations. GitHub does not render `openwave://` station invitations as clickable links in Markdown, so the Link Gateway wraps each invitation in a standard HTTPS link. Websites can use the same shareable link without building a custom launch page. The Link Gateway attempts to open the desktop application and provides a download link even when no URL handler is registered. Direct `openwave://` links still work where supported but bypass the retry and download options.

[![Buy me a coffee](https://img.shields.io/static/v1?label=Buy%20me%20a&message=coffee&color=important&style=flat&logo=buy-me-a-coffee&logoColor=white)](https://www.buymeacoffee.com/stevenjdh)

## Features

* Automatic validation of station invitations and warnings for private addresses.
* Station invitation protocol (`openwave://`) hand-off to system URL handler.
* Native sharing in supported browsers and devices.
* QR code generation with PNG downloads.
* Installable Progressive Web App (PWA) with Add to Home Screen (A2HS) support for offline use.
* Support for browserconfig.xml for Windows tiles and other agents that support it.
* Responsive layout for desktop and mobile browsers.
* Open Graph (OG) tags for various social media platform previews.
* Local Jekyll builds with live reload using same process as GitHub Pages.

## Prerequisites

* [Docker](https://www.docker.com/products/docker-desktop)/[Rancher](https://rancherdesktop.io) Desktop for running containers.
* make CLI 3+ installed. Windows users can install from [here](https://gnuwin32.sourceforge.net/packages/make.htm), and add the bin folder to the system `PATH`.

## Building and running locally
With the prerequisites installed, run the following command from the repository root.

```bash
make start-site
```

Jekyll serves the Link Gateway at http://localhost:4000/ with live reload. Links generated locally point to the preview server. Use `make start-site clean=1` to rebuild without cached layers, `make logs-site` to follow the logs, and `make stop-site` to stop and remove the container. Use `make` or `make help` for a full list of commands.

## Usage

### Generate a shareable link
The `#invite=` fragment contains the station invitation, so include the full URL when sharing a link in Markdown or on a website.

1. Using the desktop application, open the Station workspace. In the `Share your station` card, select `URL` under `Share format`, and copy the station invitation. The other formats already use the link gateway.
2. Paste the invitation into the `Invitation URL` field on the [Link Gateway](https://stevenjdh.github.io/OpenWave-P2P-Radio/) and optionally enter a station name.
3. Select `Test shareable link` to open the link in a new tab or window.
4. Select `Copy shareable link`, `Share station link`, or `Show QR code`. Native sharing is available on supported browsers and devices.

### Tune in to a station
The Link Gateway passes the original station invitation to the desktop application through the registered [URL handler](../docs/OPENWAVE-P2P-RADIO.md#invitations-and-website-sharing). The station must be broadcasting and reachable for playback to begin.

1. Open a shareable link or scan a station QR code.
2. If needed, select `Download the application` and install OpenWave P2P Radio from the [Releases](https://github.com/StevenJDH/OpenWave-P2P-Radio/releases) page. Register the URL handler under `Invitation link handler` in Settings.
3. Select `Open in OpenWave` if the application does not open automatically. Allow the browser to launch the application if prompted.

## Service worker
Service worker registration is disabled on `localhost`, `127.0.0.1`, and `[::1]`. To test offline support and updates locally, run `make start-site` and open http://openwave.localhost:4000/. The build process embeds the commit SHA (`site.github.build_revision`) in the worker script to version the named cache as `openwave-p2p-radio:<revision>`. If the revision is empty or unavailable, as in the local setup, the worker uses the build timestamp (`site.time`).

The browser normally checks for updates when either Link Gateway page opens or reloads. There is no fixed polling interval. When the script or embedded revision changes, the new worker caches both pages and the required assets, activates without waiting for open tabs to close, and removes only older Link Gateway caches. Cached files are served immediately and refreshed in the background. Reload an open page to see the latest changes. Service worker lifecycle messages appear in the browser's developer console during installation and updates.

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