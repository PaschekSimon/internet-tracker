# CLAUDE.md

Working notes for Claude and other agents on this repo. The owner does not maintain this file:
agents keep it current. `README.md` (root) and each package's `README.md` are the user-facing docs;
this file is for agents. When a package changes how it is built, run or configured, update its README too.

## How to use this file

- Read it before starting work. Add to it when you learn something a future agent would
  otherwise have to rediscover (a router quirk, a build gotcha, a decision and its reason).
- Keep entries short and factual. Fix or delete notes that turn out wrong; don't append contradictions.
- Put dated entries in **Agent notes** at the bottom (`YYYY-MM-DD: ...`), newest first.
- Never write the router password, its Base64 or its hash, or session cookies in here.

## Project map

| Folder            | What                                                                 | State       |
| ----------------- | -------------------------------------------------------------------- | ----------- |
| `taskbar-monitor` | Windows tray app, single file `Program.cs` (.NET Framework 4.x), built by `build.bat` | Usable |
| `backend`         | Spring Boot (Java 25, Maven), package `at.paschek`; only `POST /login` so far | In progress |
| `web-dashboard`   | React + TypeScript + Vite; no router data yet | In progress |

- Router password: `ROUTER_PASSWORD` in `.env` at repo root (see `.env.example`, git-ignored), or
  the taskbar monitor's settings (`%APPDATA%\RouterTaskbarMonitor\config.json`).
- `application.properties` is git-ignored.
- Project skills in `.claude/skills/`:
  - `verify-taskbar-monitor`: drive the tray app against a fake or real router and capture proof.
    Evidence goes to `.verify-runs/` (git-ignored).
  - `verify-poll-concurrency`: TLA+ model check of the monitor's poll/pause logic.

## Router API (ZTE MF282+ / DreiTube)

Reverse-engineered from the router web UI at `http://192.168.0.1` (192.168.1.1 times out),
firmware `CR_H3GATMF282PLUSV1.0.0B23`. **Full reference: [`docs/router-api.md`](docs/router-api.md)**
(all ~150 write `goformId`s, all 126 read calls, the `AD` token). This section is the short version.

### Login

- `POST /goform/goform_set_cmd_process`
- Headers: `Content-Type: application/x-www-form-urlencoded; charset=UTF-8`,
  `Origin: http://192.168.0.1`, `Referer: http://192.168.0.1/index.html`
- Body: `isTest=false&goformId=LOGIN&password=<hash>`, where
  `hash = uppercase hex of SHA256(Base64(raw_password))`
- Response `{"result":"0"}` means success. Sets `Set-Cookie: zwsd="<32 hex>"; HttpOnly`.
- Every later request needs `Cookie: zwsd="..."` and `Referer: http://192.168.0.1/index.html`.
- Session check: `loginfo` is `"ok"` when logged in. Without a valid session reads still return
  HTTP 200, but protected fields (RSRP, throughput, counters, client lists) come back as `""` and
  `loginfo` is `""`. Re-login on `loginfo != "ok"` (also keep handling 401 / `"logout"`).
- Every POST except `LOGIN` / `SET_WEB_LANGUAGE` needs `AD = md5(md5(wa_inner_version + cr_version) + RD)`
  with a fresh `RD` (`cmd=RD`) each time; see `docs/router-api.md`.

### Reading data

All reads: `GET /goform/goform_get_cmd_process?isTest=false&multi_data=1&cmd=<comma list>&_=<timestamp>`

**Signal**: `cmd=network_type,rssi,rscp,lte_rsrp,Z_rssi,Z_rscp,Z_rsrp,Z_rsrq,wan_lte_ca,lte_ca_pcell_bandwidth,lte_ca_pcell_band,lte_ca_scell_bandwidth,lte_ca_scell_band,ZCELLINFO_band`

| Field | Meaning | Example |
| --- | --- | --- |
| `lte_rsrp` / `Z_rsrp` | RSRP, dBm | `-106` |
| `Z_rsrq` | RSRQ, dB | `-17.0` |
| `Z_rssi` / `rssi` | RSSI, dBm | `-70` |
| `network_type` | Mode | `LTE_A`, `LTE` |
| `ZCELLINFO_band` | Serving band | `LTE B3` |
| `wan_lte_ca` | Carrier aggregation | `ca_activated` |
| `lte_ca_pcell_band` / `lte_ca_scell_band` | Primary / secondary band number | `3` / `1` |
| `lte_ca_*_bandwidth` | Cell bandwidth, MHz | `15.0` |

**Traffic / status** (the web UI sends a long `cmd` list; these are the useful fields):

| Field | Meaning |
| --- | --- |
| `realtime_rx_thrpt` / `realtime_tx_thrpt` | Download / upload speed, bytes/s (×8/1000 = kbit/s) |
| `realtime_time` | Session uptime, seconds |
| `realtime_rx_bytes` / `realtime_tx_bytes` | Session download / upload volume, bytes |
| `monthly_rx_bytes` / `monthly_tx_bytes` / `monthly_time` | Monthly counters |
| `wifi_access_sta_num`, `wifi_mesh_lan_access_num` | Client counts |
| `signalbar`, `network_provider`, `ppp_status`, `wan_ipaddr` | Status (`ppp_connected`, `3 AT`) |
| `loginfo` | `logout` when the session expired |

The full list the web UI requests: `modem_main_state,pin_status,opms_wan_mode,loginfo,new_version_state,current_upgrade_state,is_mandatory,wan_ipaddr,static_wan_ipaddr,ipv6_wan_ipaddr,signalbar,network_type,network_provider,ppp_status,EX_SSID1,sta_ip_status,EX_wifi_profile,guest_switch,wifi_ap_mode,SSID1,m_SSID,wifi_onoff_state,wifi_chip1_ssid1_ssid,wifi_chip2_ssid1_ssid,wifi_chip1_ssid1_access_sta_num,wifi_chip2_ssid1_access_sta_num,wifi_chip1_ssid2_access_sta_num,wifi_chip2_ssid2_access_sta_num,wifi_lbd_enable,simcard_roam,lan_ipaddr,wifi_access_sta_num,station_mac,battery_charging,battery_vol_percent,battery_pers,spn_name_data,spn_b1_flag,spn_b2_flag,wifi_chip1_ssid1_switch_onoff,wifi_chip2_ssid1_switch_onoff,realtime_tx_bytes,realtime_rx_bytes,realtime_time,realtime_tx_thrpt,realtime_rx_thrpt,monthly_rx_bytes,monthly_tx_bytes,monthly_time,date_month,data_volume_limit_switch,data_volume_limit_size,data_volume_alert_percent,data_volume_limit_unit,roam_setting_option,upg_roam_switch,ssid,wifi_enable,dial_mode,hmnc,hmcc,mnc,mcc,wlan_process,wifi_dfs_status,privacy_read_flag,wifi_mesh_sta_access_num,wifi_mesh_lan_access_num,wifi_mesh_deployed,wifi_start_mode,wifi_mesh_re_num,wan_lte_ca,pppoe_status,dhcp_wan_status,static_wan_status,sms_received_flag,sts_received_flag,sms_unread_num`
(the UI also adds `sms_received_flag_flag=0&sts_received_flag_flag=0` to the query).

**Clients**: `cmd=lan_station_list` (no `multi_data`) returns
`{"lan_station_list":[{"hostname","mac_addr","ip_addr","addr_type"}, ...]}`.

### Client design (agreed approach)

Session client that logs in and keeps the `zwsd` cookie, polls signal and traffic every 1–2 s,
re-logs in on 401 / `loginfo == "logout"`, and keeps history for graphs. The taskbar monitor
implements this; the backend should follow the same pattern and serve the web dashboard.

## Agent notes

- 2026-12-05: Wrote `docs/router-api.md` by running the UI's `js/service.js` in Node with a stubbed
  jQuery (records every request each export builds) and replaying all GET calls live. Write commands
  were NOT replayed. To redo for new firmware: fetch `/js/service.js` and the page modules under
  `/js/<menu path>.js` (paths in `/js/config/cpe/MF282/menu_4ggateway.js`). Old Wi-Fi fields
  (`SSID1`, `WPAPSK1_encode`, ...) are empty on this firmware; use `queryAccessPointInfo` etc.

- 2026-12-05: Known issues in `backend` `AuthService.login` (not fixed yet): it posts `AuthRequest`
  as JSON, but the router expects a form-encoded body; the record field is `goFormId` while the
  router wants `goformId`; the `Content-Type` header value ends with a stray `"`; a missing
  `Set-Cookie` header causes an NPE. The cookie is only printed, not stored.
- 2026-12-05: Added READMEs to `taskbar-monitor`, `backend` and `web-dashboard` (replacing Vite
  boilerplate); root README now links to them.
- 2026-12-05: Created this file. Folded in the old `implementation_plan.md` (the platform question
  is settled: taskbar app first, then backend + web dashboard) and
  `router_api_analysis_and_strategy.md` (now the Router API section above).
