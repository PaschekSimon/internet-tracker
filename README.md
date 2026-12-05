# Internet-Tracker

Tools for reading live statistics (speed, signal, uptime, clients) from a ZTE LTE/5G router.
It currently ships a Windows taskbar monitor; a Spring backend and a web dashboard are in progress.

## Overview

All tools talk to the router's built-in web API (`/goform/...`) using the admin password.
They were tested on a DreiTube (ZTE MF282+) running firmware `CR_H3GATMF282PLUSV1.0.0B23`.
Other ZTE models with the same web interface may work, but are untested:
MF283/MF283+, MF286/MF286A/MF286D, MF287/MF287+/MF287Pro, MF288, MF289F/MF289D,
MF823/MF823D, MF910, MF920 and MF79.

The router API (login hashing, endpoints, response fields) is documented in
[router_api_analysis_and_strategy.md](./router_api_analysis_and_strategy.md).

## Packages

| Folder                                | What it is                                              | Status      |
| ------------------------------------- | ------------------------------------------------------- | ----------- |
| [`taskbar-monitor`](./taskbar-monitor) | Windows tray app that shows router stats on the taskbar | Usable      |
| [`backend`](./backend)                 | Java Spring Boot service that talks to the router       | In progress |
| [`web-dashboard`](./web-dashboard)     | React + Vite dashboard in the browser                   | In progress |

## Taskbar monitor

A small bar next to the Windows 11 taskbar with two configurable lines, such as download/upload
speed, RSRP/RSRQ signal, band, connected clients, uptime or WAN IP.

### Prerequisites

- Windows with .NET Framework 4.x (preinstalled on Windows 10 and 11)
- The router reachable at `http://192.168.0.1` (changeable in the settings)

### Setup

1. Build the app:

   ```powershell
   cd taskbar-monitor
   .\build.bat
   ```

2. Start `RouterTaskbarMonitor.exe`.
3. Right-click the new tray icon, open **Settings…** and enter your router admin password.

Settings are saved to `%APPDATA%\RouterTaskbarMonitor\config.json`. The tray menu also lets you
pick what the top and bottom lines show, hide the bar, and move it back to the taskbar.

## Backend

A Spring Boot service that will log in to the router and expose its data to the web dashboard.
It is a work in progress: so far it has a `POST /login` endpoint.

Prerequisites: Java 25 and Maven.

```powershell
cd backend
mvn spring-boot:run
```

## Web dashboard

A browser dashboard for the same router stats, built with React, TypeScript and Vite.
It is a work in progress and does not show router data yet.

Prerequisites: Node.js and npm.

```powershell
cd web-dashboard
npm install
npm run dev
```

## Configuration

The router password can also come from the `ROUTER_PASSWORD` environment variable.
Copy [`.env.example`](./.env.example) to `.env` in the repository root and fill it in.
`.env` is git-ignored.

## Contributing

Open an issue describing the bug or idea, then a pull request that references it.
Please mention which router model and firmware you tested on.

## License

[MIT](./LICENSE)
