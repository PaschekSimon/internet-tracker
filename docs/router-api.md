# ZTE MF282+ (DreiTube) router API

API reference for the web interface of the ZTE MF282+ LTE router sold by Drei Austria as "DreiTube".
Firmware `CR_H3GATMF282PLUSV1.0.0B23` (`wa_inner_version` `BD_H3GATMF282PLUSMODV1.0.0B23`), web UI at
`http://192.168.0.1`.

## How this was produced

- **Source**: every endpoint below comes from the router's own web UI JavaScript. `js/service.js` holds
  the UI's whole API layer (301 exported functions). Each function was run in Node against a stubbed
  jQuery, which recorded the exact request it builds: method, `cmd` or `goformId`, and parameters.
  Page modules (`js/adm/*.js`, `js/firewall/*.js`, ...) build a few more commands themselves; those were
  read from the source.
- **Live check, 2026-12-05**: all 126 distinct read requests were sent to the real router from a
  logged-in browser session. All returned HTTP 200 with JSON. Where the response keys differ from the
  `cmd` name, that is noted below.
- **Write commands were not sent.** Their parameters come from the UI source only, not from live
  traffic, because sending them changes router settings, sends SMS or reboots the device.
- Values in examples are redacted or made up where they are personal (IMEI, IMSI, phone numbers,
  MACs, SSIDs, passwords, IPs).

## Conventions

### Endpoints

| Purpose | Request |
| --- | --- |
| Read values | `GET /goform/goform_get_cmd_process?isTest=false&cmd=<names>[&multi_data=1]&_=<ms timestamp>` |
| Change something | `POST /goform/goform_set_cmd_process`, form body `isTest=false&goformId=<ID>&<params>[&AD=<token>]` |
| Firmware upload | `POST /cgi-bin/upload.cgi` (multipart), then `goformId=CPE_UPGRADE` or `MODEM_UPGRADE` |
| Settings backup | `POST /cgi-bin/ExportSettings.sh` (downloads `CPE_settings*.dat`) |
| Settings restore | `POST /cgi-bin/upload_settings.cgi` (multipart, a `CPE_settings*.dat` file) |
| Syslog export | `POST /cgi-bin/ExportSyslog.sh` |

- `cmd` takes a comma-separated list. With **more than one name, add `multi_data=1`**; the response is
  then one flat JSON object with one key per name. Without it, use a single name.
- Some `cmd` names are not fields but "queries" whose response uses different keys, e.g.
  `cmd=current_network` returns `strFullName, strShortName, strNumeric, nRat, strBearer`, and
  `cmd=queryAccessPointInfo` returns `{"ResponseList":[...]}`. These are marked in the read tables.
- Unknown `cmd` names are not an error: the response contains the name with an empty string.
- `_` is only a cache buster (jQuery `cache:false`).
- Set responses are `{"result":"success"}` or `{"result":"failure"}`; `LOGIN` returns `{"result":"0"}`
  on success (see below).
- Required headers on every request after login: `Cookie: zwsd="<32 hex>"` and
  `Referer: http://192.168.0.1/index.html`. POSTs use
  `Content-Type: application/x-www-form-urlencoded; charset=UTF-8`. The UI also sends
  `X-Requested-With: XMLHttpRequest`.
- Lists in parameters (ids, MACs) are joined with `;` and end with a trailing `;`, e.g. `delete_id=1;3;`.

### Authentication

1. `POST goformId=LOGIN&password=<hash>` where
   `hash = upper-case hex(SHA256(Base64(password)))` (verified: the UI's `SHA256()` returns upper-case).
2. Success: `{"result":"0"}` (the UI also accepts `"4"`) and `Set-Cookie: zwsd="<32 hex>"; HttpOnly`.
   Failures: `"1"` = login failed, `"2"` = another user is logged in, `"3"` = wrong password.
   Remaining attempts and lockout: `psw_fail_num_str` and `login_lock_time` (`-1` = not locked) from
   `cmd=modem_main_state,puknumber,pinnumber,opms_wan_mode,psw_fail_num_str,login_lock_time,diag_sleep_flag&multi_data=1`
   (readable without login).
3. Logged in, `cmd=loginfo` returns `"ok"`.

**Not logged in, reads still return HTTP 200.** Public fields (for example `network_type`,
`ppp_status`, `signalbar`, `modem_main_state`, `Language`, `cr_version`, `RD`, `imei`) keep their
values; protected fields come back as `""` (`lte_rsrp`, `realtime_rx_thrpt`, `monthly_rx_bytes`,
`lan_station_list`, `station_list`, ...). `loginfo` is `""`. So "session expired" shows up as
`loginfo != "ok"` or suddenly empty metrics, not reliably as a 401.

### The `AD` token (required on every POST except `LOGIN` and `SET_WEB_LANGUAGE`)

The UI config has `ACCESSIBLE_ID_SUPPORT: true`. Before each set command the UI computes:

```
wa_inner_version, cr_version = GET cmd=Language,cr_version,wa_inner_version&multi_data=1
RD                           = GET cmd=RD           (fresh nonce, read it right before each POST)
AD = md5( md5(wa_inner_version + cr_version) + RD )      // lower-case hex md5
```

and adds `AD=<token>` to the POST body. `wa_inner_version` and `cr_version` are fixed for a
firmware, so `md5(wa_inner_version + cr_version)` can be cached; `RD` must be fetched every time.

### Password-like parameters

`PASSWORD_ENCODE` is on: Wi-Fi keys (`Password`, `WPA_PreShared_Key`, `WPAPSK1_encode`) and
`CHANGE_PASSWORD.newPassword` are sent and returned **Base64-encoded**. `CHANGE_PASSWORD.oldPassword`
and `LOGIN.password` use the SHA256 hash above.

## Most useful reads (verified live)

### Signal (`getSignalStrength`)

`cmd=network_type,rssi,rscp,lte_rsrp,Z_rssi,Z_rscp,Z_rsrp,Z_rsrq,wan_lte_ca,lte_ca_pcell_bandwidth,lte_ca_pcell_band,lte_ca_scell_bandwidth,lte_ca_scell_band,ZCELLINFO_band&multi_data=1`

```json
{"network_type":"LTE_A","rssi":"-76","rscp":"","lte_rsrp":"-106","Z_rssi":"-76","Z_rscp":"",
 "Z_rsrp":"-106","Z_rsrq":"-9.0","wan_lte_ca":"ca_activated","lte_ca_pcell_bandwidth":"20.0",
 "lte_ca_pcell_band":"1","lte_ca_scell_bandwidth":"15.0","lte_ca_scell_band":"3","ZCELLINFO_band":"LTE B1"}
```

| Field | Meaning |
| --- | --- |
| `lte_rsrp` / `Z_rsrp` | RSRP, dBm |
| `Z_rsrq` | RSRQ, dB |
| `Z_rssi` / `rssi` | RSSI, dBm |
| `rscp`, `Z_rscp` | 3G only; empty on LTE |
| `network_type` | `LTE`, `LTE_A`, `WCDMA`, ... |
| `ZCELLINFO_band` | Serving band, e.g. `LTE B3` |
| `wan_lte_ca` | `ca_activated` / `ca_deactivated` |
| `lte_ca_pcell_band` / `lte_ca_scell_band` | Primary / secondary band number |
| `lte_ca_*_bandwidth` | Cell bandwidth, MHz |
| `signalbar` (status poll) | 0–5 bars |

### Status poll (`timerUpdater`, every second in the UI)

The UI's status bar requests these in one call (`multi_data=1`):

`modem_main_state, pin_status, opms_wan_mode, loginfo, new_version_state, current_upgrade_state, is_mandatory`
plus, when logged in:
`wan_ipaddr, static_wan_ipaddr, ipv6_wan_ipaddr, signalbar, network_type, network_provider, ppp_status, EX_SSID1, sta_ip_status, EX_wifi_profile, guest_switch, wifi_ap_mode, SSID1, m_SSID, wifi_onoff_state, wifi_chip1_ssid1_ssid, wifi_chip2_ssid1_ssid, wifi_chip1_ssid1_access_sta_num, wifi_chip2_ssid1_access_sta_num, wifi_chip1_ssid2_access_sta_num, wifi_chip2_ssid2_access_sta_num, wifi_lbd_enable, simcard_roam, lan_ipaddr, wifi_access_sta_num, station_mac, battery_charging, battery_vol_percent, battery_pers, spn_name_data, spn_b1_flag, spn_b2_flag, wifi_chip1_ssid1_switch_onoff, wifi_chip2_ssid1_switch_onoff, realtime_tx_bytes, realtime_rx_bytes, realtime_time, realtime_tx_thrpt, realtime_rx_thrpt, monthly_rx_bytes, monthly_tx_bytes, monthly_time, date_month, data_volume_limit_switch, data_volume_limit_size, data_volume_alert_percent, data_volume_limit_unit, roam_setting_option, upg_roam_switch, ssid, wifi_enable, dial_mode, hmnc, hmcc, mnc, mcc, wlan_process, wifi_dfs_status, privacy_read_flag, wifi_mesh_sta_access_num, wifi_mesh_lan_access_num, wifi_mesh_deployed, wifi_start_mode, wifi_mesh_re_num, wan_lte_ca, pppoe_status, dhcp_wan_status, static_wan_status, sms_received_flag, sts_received_flag, sms_unread_num`
(and `sms_received_flag_flag=0&sts_received_flag_flag=0` in the query).

| Field | Meaning | Example |
| --- | --- | --- |
| `realtime_rx_thrpt` / `realtime_tx_thrpt` | Download / upload speed, **bytes/s** | `55659` |
| `realtime_time` | Session uptime, s | `20014` |
| `realtime_rx_bytes` / `realtime_tx_bytes` | Session volume, bytes | |
| `monthly_rx_bytes` / `monthly_tx_bytes` / `monthly_time` | Monthly counters (bytes, s) | `85236409776` |
| `date_month` | Month the monthly counters belong to | |
| `ppp_status` | `ppp_connected`, `ppp_disconnected`, `ppp_connecting`, `ppp_disconnecting` | |
| `network_provider` | Operator name | `3 AT` |
| `signalbar` | 0–5 | `2` |
| `wifi_access_sta_num` | Wi-Fi clients | `1` |
| `modem_main_state` | `modem_init_complete`, `modem_waitpin`, `modem_waitpuk`, `modem_sim_undetected`, `modem_undetected`, `modem_sim_destroy`, `modem_destroy`, `modem_imsi_waitnck` | |
| `pin_status` | `0` = no PIN needed | |
| `new_version_state` | OTA state, `version_idle` when nothing to do | |
| `sms_unread_num` | Unread SMS count | `0` |
| `loginfo` | `ok` when the session is valid | |

### Connected clients

| Request | Response |
| --- | --- |
| `cmd=lan_station_list` | `{"lan_station_list":[{"hostname","mac_addr","ip_addr","addr_type"}]}` (all LAN + Wi-Fi clients known to DHCP) |
| `cmd=station_list` | `{"station_list":[{"mac_addr","hostname","ip_addr","addr_type","ssid_index"}]}` (Wi-Fi clients) |
| `cmd=queryStationList` | `{"ResponseList":[...]}` per-chip Wi-Fi station list (new chip API) |
| `cmd=station_list_guestssid` / `guest_mesh_station_list` | `{"station_list":[...]}` guest network clients |
| `cmd=hostNameList` | `{"devices":[{"hostname","mac"}]}` (names edited with `EDIT_HOSTNAME`) |

### Device information (`getDeviceInfo`)

`cmd=wifi_onoff_state,guest_switch,...,imei,imsi,sim_imsi,cr_version,wa_version,hardware_version,web_version,wa_inner_version,lan_ipaddr,mac_address,msisdn,LocalDomain,wan_ipaddr,ipv6_wan_ipaddr,pdp_type,opms_wan_mode,ppp_status,Z_rssi,Z_rsrp,Z_rsrq,ZCELLINFO_band,...&multi_data=1`
(full list in the catalogue below). Returns 55 fields; 47 had values on the test device.

### Traffic limit (`getTrafficAlertInfo`)

`cmd=data_volume_limit_switch,data_volume_limit_unit,data_volume_limit_size,data_volume_alert_percent,monthly_tx_bytes,monthly_rx_bytes,monthly_time&multi_data=1`
`data_volume_limit_unit` is `data` or `time`. For `data`, `data_volume_limit_size` is `<n>_<factor>`
and the limit is `n × factor` MB (factor `1024` = GB). For `time` it is hours.

### Network selection

- `cmd=current_network_mode,m_netselect_save,net_select_mode,net_select,ppp_status,modem_main_state&multi_data=1`
  → `net_select_mode` (`auto_select`/`manual_select`), `net_select` (bearer preference, `Only_LTE`
  on the test device; set with `SET_BEARER_PREFERENCE`).
- `cmd=current_network` → `strFullName, strShortName, strNumeric` (MCC+MNC, e.g. `23205`),
  `nRat` (`7` = LTE), `strBearer` (`LTE_A`).
- Manual scan: `POST SCAN_NETWORK`, then poll `cmd=m_netselect_status` until done, then read
  `cmd=m_netselect_contents` / `m_netselect_result`.

### SMS

- `cmd=sms_data_total&page=0&data_per_page=500&mem_store=1&tags=10&order_by=order+by+id+desc`
  → `{"messages":[{"id","number","content","tag","date","draft_group_id"}]}`.
  `content` is UCS-2 hex. `tag`: `1` unread, `2` sent, `3` send failed, `4` draft (the UI filters
  drafts with `tags=4`); `tags=10` means all. `mem_store`: `1` device (SMS page), `0` SIM (SIM messages page).
- `cmd=sms_capacity_info` → `sms_nv_total, sms_sim_total, sms_nv_rev_total, sms_nv_send_total, sms_nv_draftbox_total, sms_sim_rev_total, sms_sim_send_total, sms_sim_draftbox_total`.
- `cmd=sms_parameter_info` → `sms_para_sca` (service centre), `sms_para_mem_store`,
  `sms_para_validity_period`, `sms_para_status_report`.
- `cmd=sms_cmd_status_info&sms_cmd=<n>` → `sms_cmd, sms_cmd_status_result` (`3` = done); poll after
  `SEND_SMS` / `DELETE_SMS`.
- `cmd=sms_status_rpt_data&page=0&data_per_page=...` → `{"messages":[...]}` delivery reports.

### Wi-Fi (chip API used by this firmware)

The old field names (`SSID1`, `WPAPSK1_encode`, `AuthMode`, `Channel`, `m_SSID`, ...) still exist in
`service.js` but **return empty on this firmware**. The UI uses the chip/access-point "query"
commands instead:

| `cmd` | Response |
| --- | --- |
| `queryWiFiModuleSwitch` | `{"WiFiModuleSwitch":"1"}` |
| `queryAccessPointInfo` | `{"ResponseList":[{"ChipIndex","AccessPointIndex","AccessPointSwitchStatus","SSID","ApMaxStationNumber","AuthMode","EncrypType","Password","ApIsolate","ApBroadcastDisabled",...}]}`, 4 entries: 2 chips (0 = 2.4 GHz, 1 = 5 GHz) × 2 APs (0 = main, 1 = guest). `Password` is Base64. |
| `queryWiFiChipAdvancedInfo` | `{"ResponseList":[{"ChipIndex","CountryCode","Channel","BandWidth","Band","WirelessMode"}]}` |
| `queryWpsStatus` | `{"ResponseList":[{"ChipIndex","WpsStatus","WpsMode","ActiveWpsAccessPointIndex"}]}` |
| `queryWiFiCoverage` | `{"WiFiCoverage":"long_mode"}` |
| `queryDeviceAccessControlList` | `{"AclMode","WhiteMacList","BlackMacList","WhiteNameList","BlackNameList"}` |
| `queryChannelScanResult&ChipIndex=0\|1` | `{"ResponseList":[{"Channel","ChannelRssiLevel","ApRssi","MacAddr","Ssid","IsMe"}]}` (neighbouring networks) |
| `queryChannelScanStatus` | `{"ChannelScanStatus":"0"}` |
| `queryAutoOptimizeWiFiChannelStatus` | `{"EnableOption":"1"}` |
| `queryGuestHotspotAccessLimitation` | `{"GuestLimitationEnabled","GuestAccessExpireSpan","GuestBlockList":[]}` |

### Firmware update (OTA)

| `cmd` | Response |
| --- | --- |
| `new_version_state` / `current_upgrade_state` / `upgrade_result` | State strings |
| `update_info` | `filesname, size, description, version` |
| `pack_size_info` | `pack_total_size, download_size` (download progress) |
| `GetUpgAutoSetting` | `UpgMode, UpgIntervalDay, UpgRoamPermission` |
| `dm_last_check_time`, `dm_update_successful_time` | Timestamps |

### Other reads with renamed response keys

| `cmd` | Response keys |
| --- | --- |
| `ConnectionMode` | `connectionMode` (`auto_dial`/`manual_dial`), `autoConnectWhenRoaming` |
| `pbm_data_info` / `pbm_data_total` | `pbm_data:[{pbm_id,pbm_index,pbm_location,pbm_name,pbm_number,pbm_type,...}]` |
| `pbm_capacity_info&pbm_location=pbm_sim` | `pbm_sim_type, pbm_sim_max_record_num, pbm_sim_used_record_num, pbm_sim_max_name_len, pbm_sim_max_number_len` |
| `pbm_capacity_info&pbm_location=pbm_native` | `pbm_dev_max_record_num, pbm_dev_used_record_num` |
| `childGroupList` | `devices:[...]` (parental control) |
| `site_white_list` | `siteList:[...]` |
| `ussd_data_info` | `ussd_action, ussd_dcs, ussd_data` |

## Write commands (`POST /goform/goform_set_cmd_process`)

Every row is sent as `isTest=false&goformId=<ID>&<params>&AD=<token>` (no `AD` for `LOGIN` and
`SET_WEB_LANGUAGE`). "Parameters" lists the body fields; `name=value` gives a fixed value or what the
UI puts there. "UI function" is the `service.js` export that sends it. Rows marked IPv4-only are
variants the UI uses when IPv6 support is off; this firmware has it on.

Exceptions: `USSD_PROCESS` with `USSD_operator=ussd_cancel` is sent as a GET to
`/goform/goform_set_cmd_process`. After `SEND_SMS`, `DELETE_SMS` or `USSD_PROCESS`, the UI polls
`sms_cmd_status_info` / `ussd_write_flag` / `ussd_data_info` for the outcome.

**Careful**: `REBOOT_DEVICE`, `RESTORE_FACTORY_SETTINGS`, `DISCONNECT_NETWORK`, `CHANGE_PASSWORD`,
`switchWiFiModule` and the upgrade commands take effect immediately.

### Session & account

| goformId | Parameters | UI function |
| --- | --- | --- |
| `CHANGE_PASSWORD` | `newPassword`=Base64(newPassword), `oldPassword`=SHA256(Base64(oldPassword)) upper-hex | changePassword |
| `KEY_LOG_SWITCH` | `zte_syslog_enable`, `key_syslog_name` | setKeyLogSettings |
| `LOGIN` | `password`=SHA256(Base64(password)) upper-hex | login |
| `LOGOUT` | (none) | logout |
| `REDIRECT_REDIRECT_OFF` | (none) | setRedirectOff |
| `SET_PRIVACY_NOTICE` | `privacy_read_flag` | setHaveReadPrivacyNote |
| `SET_READ_KEY_LOG_WARNING` | `key_log_warning_flag` | setKeyLogWarningNote |
| `SET_WEB_LANGUAGE` | `Language` | setLanguage |
| `WEB_LOGIN_CHECK` | `check`=Base64(check) | checkUserInputPwd |

### Mobile connection, APN & network selection

| goformId | Parameters | UI function |
| --- | --- | --- |
| `APN_PROC` | `(same as APN_PROC_EX)`=IPv4-only variant; this firmware uses APN_PROC_EX | addOrEditApn, deleteApn, setDefaultApn |
| `APN_PROC_EX` | `apn_action`=delete / set_default / save, `apn_mode`=manual, `index`, `profile_name`=profileName, `wan_dial`=*99#, `apn_select`=manual, `pdp_type`=pdpType, `pdp_select`=auto, `pdp_addr`, `wan_apn`=wanApn, `ppp_auth_mode`=authMode, `ppp_username`=username, `ppp_passwd`=password, `dns_mode`=dnsMode, `prefer_dns_manual`=dns1, `standby_dns_manual`=dns2, `ipv6_wan_apn`=wanApnV6, `ipv6_ppp_auth_mode`=authModeV6, `ipv6_ppp_username`=usernameV6, `ipv6_ppp_passwd`=passwordV6, `ipv6_dns_mode`=dnsModeV6, `ipv6_prefer_dns_manual`=dns1V6, `ipv6_standby_dns_manual`=dns2V6 | deleteApn, setDefaultApn, addOrEditApn |
| `CHANGE_MODE` | `change_mode` | switchPortForLog |
| `CONNECT_NETWORK` | (none) | connect |
| `DATA_LIMIT_SETTING` | `data_volume_limit_switch`=dataLimitChecked | setTrafficAlertInfo |
| `DISCONNECT_NETWORK` | (none) | disconnect |
| `FLOW_CALIBRATION_MANUAL` | `calibration_way`=way, `time`=0, `data`=0 | trafficCalibration |
| `OPERATION_MODE` | (none) | SetOperationMode |
| `RESET_DATA_COUNTER` | (none) | clearTraffic |
| `SCAN_NETWORK` | (none) | scanForNetwork |
| `SET_BEARER_PREFERENCE` | `BearerPreference`=strBearerPreference | setBearerPreference |
| `SET_CONNECTION_MODE` | `ConnectionMode`=connectionMode, `roam_setting_option`=isAllowedRoaming | setConnectionMode |
| `SET_NETWORK` | `NetworkNumber`=operator MCC+MNC | setNetwork |
| `UNLOCK_NETWORK` | `unlock_network_code` | unlockNetwork |

### SIM PIN

| goformId | Parameters | UI function |
| --- | --- | --- |
| `DISABLE_PIN` | `OldPinNumber`=oldPin | disablePin |
| `ENABLE_PIN` | `OldPinNumber`=oldPin, `NewPinNumber`=newPin | enablePin, changePin |
| `ENTER_PIN` | `PinNumber` | enterPIN |
| `ENTER_PUK` | `PUKNumber`, `PinNumber` | enterPUK |

### SMS, USSD & phonebook

| goformId | Parameters | UI function |
| --- | --- | --- |
| `ALL_DELETE_SMS` | `which_cgi`=location | deleteAllMessages |
| `DELETE_SMS` | `msg_id`=ids.join(); | deleteMessage |
| `PBM_CONTACT_ADD` | `location`, `name`=encodeMessage(name), `mobilephone_num`=mobile_phone_number, `edit_index`=index | savePhoneBook |
| `PBM_CONTACT_DEL` | `del_option`=delete_num, `delete_id`=indexs.join(), `del_all_location`=location, `del_group`=group | deletePhoneBooks, deleteAllPhoneBooks, deleteAllPhoneBooksByGroup |
| `SAVE_SMS` | `SMSMessage`=escapeMessage(encodeMessage(message)), `SMSNumber`=numbers.join();, `Index`=index, `sms_time`=currentTimeString, `draft_group_id`=groupId | saveSMS |
| `SEND_SMS` | `Number`=number, `sms_time`=getCurrentTimeString(), `MessageBody`=escapeMessage(encodeMessage(message)), `ID`=id | sendSMS |
| `SET_MESSAGE_CENTER` | `save_time`=validity, `MessageCenter`=centerNumber, `status_save`=deliveryReport, `save_location`=native | setSmsSetting |
| `SET_MSG_READ` | `msg_id`=ids.join();, `tag`=0 | setSmsRead |
| `USSD_PROCESS` | `USSD_operator`=ussd_send / ussd_reply / ussd_cancel, `USSD_send_number`=code (send), `USSD_reply_number`=reply (reply) | getUSSDResponse, USSDReplyCancel |

### Wi-Fi (chip/access-point API)

| goformId | Parameters | UI function |
| --- | --- | --- |
| `enableOptimizeWiFiChannelAutomatically` | `EnableOption` | setAutoOptimizeWiFiChannelStatus |
| `optimizeWiFiChannelAutomatically` | `ChipIndex` | setOptiChannel |
| `removeMacFromGuestBlockList` | `RemovedMacList` | removeFromGuestBlockList |
| `selectWiFiChannelManually` | `ChipIndex`, `SelectedChannel` | setOptiSelectChannel |
| `setAccessPointInfo` | `ChipIndex`=0=2.4 GHz, 1=5 GHz, `AccessPointIndex`=0=main, 1=guest, `AccessPointSwitchStatus`=0/1, `SSID`, `ApIsolate`=0/1, `AuthMode`=OPEN/WPA2PSK/WPAPSKWPA2PSK/..., `ApBroadcastDisabled`=0/1, `cipher`, `EncrypType`=cipher or NONE, `Password`=Base64(pw), `ApMaxStationNumber`=n | setWifiAccessPointInfo |
| `setAccessPointInfo_CAP` | `ChipIndex`=9, `AccessPointIndex`=0, `AuthMode`=mode, `Password`=Base64(pw), `SSID`, `ApBroadcastDisabled`=0/1, `cipher`=CCMP/TKIPCCMP, `ApMaxStationNumber`=n | (mesh pages) |
| `setAccessPointInfo_chip1_2` | `ChipIndex`=9, `AccessPointIndex`, `AccessPointSwitchStatus`, `SSID`, `ApIsolate`, `AuthMode`, `ApBroadcastDisabled`, `ApMaxStationNumber`, `ApMaxStationNumber_5G`, `EncrypType`=NONE | setWifiAccessPointInfo1_2 |
| `setDeviceAccessControlList` | `AclMode`, `WhiteMacList`, `BlackMacList`, `WhiteNameList`, `BlackNameList` | setDeviceAccessControlList |
| `setWiFiChipAdvancedInfo` | `ChipIndex`, `WirelessMode`, `CountryCode`, `Channel`, `BandWidth`, `Band`, `abg_rate`=rate | setWifiChipAdvanceInfo |
| `setWiFiChipAdvancedInfo24G_5G` | `ChipIndex`, `WirelessMode`, `CountryCode`, `Channel`, `WirelessMode_5G`, `CountryCode_5G`, `Channel_5G`, `BandWidth`, `BandWidth_5G`, `Band`, `Band_5G`, `abg_rate`=rate | setWifiWholeChipAdvanceInfo |
| `setWiFiCoverage` | `WiFiCoverage` | setWifiCoverageInfo |
| `startScanChannelForOptimization` | `ChipIndex` | ScanWifiChannel |
| `startWps` | `ChipIndex`, `ActiveWpsAccessPointIndex`, `WpsMode` | setWifiWpsStart |
| `startWps_CAP` | `ChipIndex`, `ActiveWpsAccessPointIndex`, `WpsMode` | setWifiWpsStartCap |
| `switchGuestAccessExpireSpan` | `SwitchOption`, `GuestExpireSpan` | setSwitchGuestAccessExpireSpan |
| `switchWiFiChip` | `ChipEnum`, `GuestEnable`, `wifi_lbd_enable` | setWifiChipSwitchStatus |
| `switchWiFiDfs` | `SwitchOption` | setDfsSwitchStatus |
| `switchWiFiModule` | `SwitchOption` | setWifiModuleSwitchStatus |

### Wi-Fi (legacy)

| goformId | Parameters | UI function |
| --- | --- | --- |
| `2_4_OPTIMIZATION_WIFI` | `channel` | setOptiChannel24G |
| `2_4_SCAN_WIFI_CHANNEL` | (none) | ScanWifiChannel24G |
| `5_0_OPTIMIZATION_WIFI` | `channel` | setOptiChannel5G |
| `5_0_SCAN_WIFI_CHANNEL` | (none) | ScanWifiChannel5G |
| `DEL_GUEST_SSID` | `mac` | removeLimitedGuestSSID |
| `DHCP_GUEST_SETTING` | `guest_ssid_router_enable`=1, `guest_lan_ipaddr`=ipAddressGuest, `guest_dhcpEnabled`=DISABLE, `dhcp_reboot_flag`=1 | setLanInfoGuest |
| `DISABLED_WIFI_CHANNEL_SET` | `wifi_acs_disable_ch_for_zb_flag` | setWifiZigbeeAntiInterference |
| `MANAGE_GUEST_SSID` | `guest_acl_mode`=guestAclMode, `guest_access_time`=guestAccessTime | setGuestManageInfo |
| `SET_M_WIFI_INFO` | `m_WirelessMode`=mode, `m_CountryCode`=countryCode, `m_wifi_band`=wifiBand, `m_Channel`=channel, `abg_rate`=rate, `m_wifi_11n_cap`=bandwidth | setWifiAdvance_5G |
| `SET_WIFI_AP_MODE` | `guest_switch`=m_ssid_enable, `wifi_ap_mode`=wifiEnabled | setWifiBasicMultiSSIDSwitch |
| `SET_WIFI_COVERAGE` | `wifi_coverage`=wifiRangeMode | setWifiRange |
| `SET_WIFI_EACS` | `wifi_eacs_enable`=eacsEnable, `wifi_eacs_interval` | setWifiEacsStatus |
| `SET_WIFI_INFO` | `wifiMode`=mode, `countryCode`, `wifi_band`=wifiBand, `selectedChannel`=channel, `abg_rate`=rate, `wifi_11n_cap`=bandwidth | setWifiAdvance_24G |
| `SET_WIFI_M_SSID1_SETTINGS` | `m_SSID`=SSID, `m_HideSSID`=broadcast, `m_MAX_Access_num`=station, `m_AuthMode`=AuthMode, `cipher`, `m_NoForwarding`=NoForwarding, `m_EncrypType`=NONE | setWifiBasic_5G |
| `SET_WIFI_M_SSID2_SETTINGS` | `m_SSID2`=m_SSID, `m_HideSSID2`=m_broadcast, `m_MAX_Access2_num`=m_station, `m_AuthMode2`=m_AuthMode, `cipher`=m_cipher, `m_NoForwarding2`=m_NoForwarding, `m_EncrypType2`=NONE | setWifiBasic4SSID2_5G |
| `SET_WIFI_SECURITY_INFO` | `AuthMode` | setSecurityInfo |
| `SET_WIFI_SLEEP_INFO` | `sysIdleTimeToSleep`=sleepMode | setSleepMode |
| `SET_WIFI_SSID1_SETTINGS` | `ssid`=SSID, `broadcastSsidEnabled`=broadcast, `MAX_Access_num`=station, `security_mode`=AuthMode, `cipher`, `NoForwarding`, `security_shared_mode`=NONE | setWifiBasic_24G |
| `SET_WIFI_SSID2_SETTINGS` | `ssid2`=m_SSID, `broadcastSsidEnabled2`=m_broadcast, `MAX_Access2_num`=m_station, `AuthMode2`=m_AuthMode, `cipher`=m_cipher, `NoForwarding2`=m_NoForwarding, `EncrypType2`=NONE | setWifiBasic4SSID2_24G |
| `WIFI_DFS_SET` | `wifi_dfs_enable`=dfsEnable | setDfsSwitch |
| `WIFI_M_WPS_APPIN_GENERATE` | `m_wifi_wps_index`=wpsIndex | generatePinBySer_5g |
| `WIFI_M_WPS_SET` | `m_WPS_SSID`=wpsSSID, `m_wps_mode`=wpsType, `m_wifi_wps_index`=wpsIndex | openWps_5g |
| `WIFI_MAC_FILTER` | `ACL_mode`, `macFilteringMode`=ACL_mode, `wifi_hostname_black_list`, `wifi_mac_black_list` | setMacFilter |
| `WIFI_SELECT_CHANEL_24_SET` | `wifi_select_ch_24` | setOptiSelectChannel24G |
| `WIFI_SELECT_CHANEL_5_SET` | `wifi_select_ch_5` | setOptiSelectChannel5G |
| `WIFI_SPOT_PROFILE_UPDATE` | `wifi_profile`=apList.0.profileName,apList.0.fromProvider,apList.0.connectStatus,apList.0.signal,apList.0.ssid,apList.0.authMode,apList.0.encryptType,apList.0.password,apList.0.keyID, `wifi_profile1`, `wifi_profile2`, `wifi_profile3`, `wifi_profile4`, `wifi_profile5`, `wifi_profile_num`=1, `wifi_update_profile`, `action`=modify | saveHotspot, deleteHotspot |
| `WIFI_STA_CONTROL` | `wifi_sta_connection`=ap_station_enable, `ap_station_mode` | setAPStationBasic |
| `WIFI_WPS_APPIN_GENERATE` | `wifi_wps_index`=wpsIndex | generatePinBySer |
| `WIFI_WPS_SET` | `WPS_SSID`=wpsSSID, `wps_mode`=wpsType, `wifi_wps_index`=wpsIndex | openWps |
| `WLAN_SET_STA_CON` | `EX_SSID1`, `EX_AuthMode`, `EX_EncrypType`, `EX_DefaultKeyID`, `EX_WEPKEY`, `EX_WPAPSK1`, `EX_wifi_profile` | connectHotspot |
| `WLAN_SET_STA_DISCON` | (none) | disconnectHotspot |
| `WLAN_SET_STA_REFRESH` | (none) | searchHotspot |

### Mesh

| goformId | Parameters | UI function |
| --- | --- | --- |
| `MESH_FOTA_GET_INFO_BEGIN` | (none) | strikeMeshDeviceGetVersionInfo |
| `MESH_FOTA_UPDATE_ALL` | `select_op` | updateMeshDeviceAllNode |
| `MESH_FOTA_UPDATE_BYMAC` | `macAddress`, `web_mesh_type`, `select_op` | updateMeshDeviceSignalNode |
| `MESH_SWITCH` | `mesh_switch`, `mesh_role`, `mesh_set_flag` | setMeshNetworkSwitch |
| `REMOVE_MESH_NODE` | `macAddress`, `web_mesh_type`, `RE_macAddressList` | removeMeshNetworkDevice |
| `SEARCH_MESH_NODE` | `macAddress`, `web_mesh_type` | searchMeshNetworkDevice |
| `setAccessPointGuidingWithMesh` | `mesh_switch`=0/1, `mesh_role`=role, `ChipIndex`=chip, `AccessPointIndex`=ap, `SSID`, `AuthMode`=mode, `cipher`, `EncrypType`=cipher or NONE, `Password`=Base64(pw), `SSID_guest`=SSID, `AuthMode_guest`=mode, `cipher_guest`=cipher, `EncrypType_guest`=cipher or NONE, `Password_guest`=Base64(pw) | setWifiAccessPointInfoWithOpenMesh |

### LAN, DHCP & bridge

| goformId | Parameters | UI function |
| --- | --- | --- |
| `BRIDGE_DHCP_LEASE_TIME_SET` | `bridge_dhcp_lease_time`=bridgeLeaseTime | setBridgeLeaseTime |
| `BRIDGE_LAN_STATE_SET` | `lte_bridge_lan_state`=bridgeLanSwitch | setBridgeLanSwitch |
| `DHCP_RESERVATION_ADD` | `host_name`=host name, `mac_addr`=MAC, `ip_addr`=IP, `domain` | addStaticAddress |
| `DHCP_RESERVATION_DEL` | `mac_addr`=MAC1;MAC2; | delStaticAddrRules |
| `DHCP_RESERVATION_TO_STATIC` | (none) | setBindIPInfo |
| `DHCP_SETTING` | `lanIp`=ipAddress, `lanNetmask`=subnetMask, `lanDhcpType`=DISABLE, `dhcp_reboot_flag`=1, `gateway_domain`=domainName, `mac_ip_reset` | setGuestLanInfo, setLanInfo |
| `EDIT_HOSTNAME` | `mac`, `hostname` | editHostName |
| `SET_DEVICE_MTU` | `mtu`=MtuValue, `tcp_mss`=MssValue | setMtu |
| `SET_STATIC_ADDRESS` | `mac_ip_status`=StaticAddressFlag | setDHCPStaticAddressRules |
| `STATIC_ADDRESS_ADD` | `host_name`=host name, `mac_address`=MAC, `ip_address`=IP | addStaticAddress |
| `STATIC_ADDRESS_DEL` | `index`=id1;id2; | delStaticAddrRules |

### Firewall, port forwarding & parental control

| goformId | Parameters | UI function |
| --- | --- | --- |
| `ADD_DEVICE` | `mac`=macAddress | addChildGroup |
| `ADD_IP_PORT_FILETER` | `(same as ADD_IP_PORT_FILETER_V4V6, without ip_version)`=IPv4-only variant | setPortFilter |
| `ADD_IP_PORT_FILETER_V4V6` | `ip_version`=ipType, `mac_address`=macAddress, `dip_address`=destIpAddress, `sip_address`=sourceIpAddress, `dFromPort`=destPortStart, `dToPort`=destPortEnd, `sFromPort`=sourcePortStart, `sToPort`=sourcePortEnd, `action`, `protocol`, `comment` | setPortFilter |
| `ADD_PORT_MAP` | `portMapEnabled`=portMapEnable, `fromPort`=sourcePort, `ip_address`=destIpAddress, `toPort`=destPort, `protocol`, `comment` | setPortMap, enablePortMap |
| `ADD_WHITE_SITE` | `name`, `site` | saveSiteWhite |
| `BASIC_SETTING` | `portFilterEnabled`=portFilterEnable, `defaultFirewallPolicy`=defaultPolicy | setPortFilterBasic |
| `DEL_DEVICE` | `mac` | removeChildGroup |
| `DEL_IP_PORT_FILETER` | `delete_id`=id1;id2; | deleteFilterRules |
| `DEL_IP_PORT_FILETER_V4V6` | `delete_id_v6`, `delete_id`=indexs.filter().join(); | deleteFilterRules |
| `DEL_PORT_MAP` | `delete_id`=indexs.join(); | deleteMapRules |
| `DMZ_SETTING` | `DMZEnabled`=dmzSetting | setDmzSetting |
| `FW_FORWARD_ADD` | `ipAddress`, `portStart`, `portEnd`, `protocol`, `comment` | setPortForward |
| `FW_FORWARD_DEL` | `delete_id`=indexs.join(); | deleteForwardRules |
| `FW_SYS` | `remoteManagementEnabled`=remoteFlag, `pingFrmWANFilterEnabled`=pingFlag | setSysSecurity |
| `REMOTE_MANAGEMENT_ADD` | `sourceIPAddress`=start IP, `endIPAddress`=end IP | addRemoteManagement |
| `REMOTE_MANAGEMENT_DELETE` | `remote_management_delete_id`=id1;id2; | delRemoteManageRules |
| `REMOVE_WHITE_SITE` | `ids`=ids.join() | removeSiteWhite |
| `SAVE_TIME_LIMITED` | `time_limited`=time | saveTimeLimited |
| `SAVE_TSW` | `web_wake_switch`=openEnable, `web_sleep_switch`=closeEnable | saveTsw |
| `UPNP_SETTING` | `upnp_setting_option`=upnpSetting | setUpnpSetting |
| `URL_FILTER_ADD` | `addURLFilter`=URL | addUrlFilterRule |
| `URL_FILTER_DELETE` | `url_filter_delete_id`=id1;id2; | deleteSelectedRules |
| `VIRTUAL_SERVER` | `PortForwardEnable`=portForwardEnable | enableVirtualServer |

### Device & system

| goformId | Parameters | UI function |
| --- | --- | --- |
| `CIRCLE_LIGHT_SWITCH` | `circle_led_light`, `body_led_breath` | setLedSwitch |
| `CPE_UPGRADE` | `(none)`=after uploading root_uImage via /cgi-bin/upload.cgi | SendUpgradeMessage |
| `DDNS` | `DDNS_Enable`=0/1, `DDNS_Mode`=mode, `DDNSProvider`=provider, `DDNSAccount`=account, `DDNSPassword`=password, `DDNS`=domain name | setDDNSForward |
| `DLNA_RESCAN` | (none) | rescanDlna |
| `DLNA_SETTINGS` | `dlna_language`=language, `dlna_name`=deviceName, `dlna_share_audio`=shareAudio, `dlna_share_video`=shareVideo, `dlna_share_image`=shareImage | setDlnaSetting |
| `GOFORM_HTTPSHARE_CHECK_FILE` | `path_SD_CARD`=path | checkFileExists |
| `HTTPSHARE_AUTH_SET` | `HTTP_SHARE_STATUS`=Disabled, `HTTP_SHARE_WR_AUTH`=readOnly, `HTTP_SHARE_FILE`=share_file | setSdCardSharing |
| `HTTPSHARE_DEL` | `path_SD_CARD`=path, `name_SD_CARD`=names, `path_SD_CARD_time`=time string, `path_SD_CARD_time_unix`=unix seconds | deleteFilesAndFolders |
| `HTTPSHARE_ENTERFOLD` | `path_SD_CARD`=path, `indexPage`=index | getFileList |
| `HTTPSHARE_FILE_RENAME` | `path_SD_CARD`=path, `OLD_NAME_SD_CARD`=oldPath, `NEW_NAME_SD_CARD`=newPath, `path_SD_CARD_time`=time string, `path_SD_CARD_time_unix`=unix seconds | fileRename |
| `HTTPSHARE_MODE_SET` | `mode_set`=usb_mode | setSdCardMode |
| `HTTPSHARE_NEW` | `path_SD_CARD`=path, `path_SD_CARD_time`=time string, `path_SD_CARD_time_unix`=unix seconds | createFolder |
| `IF_UPGRADE` | `select_op`=selectOp | setUpgradeSelectOp |
| `MGMT_CONTROL_POWER_ON_SPEED` | `mgmt_quicken_power_on`=fastbootEnabled, `need_hard_reboot` | setFastbootSetting |
| `MODEM_UPGRADE` | `(none)`=after uploading a modem image via /cgi-bin/upload.cgi | SendUpgradeMessage |
| `QUICK_SETUP` | `apn_mode`=apnMode, `Profile_Name`, `APN_name`, `ppp_auth_mode`, `ppp_username`, `ppp_passwd`, `SSID_name`, `SSID_Broadcast`, `Encryption_Mode_hid`, `security_shared_mode`, `WPA_PreShared_Key`=Base64(WPA_PreShared_Key), `wep_default_key`, `WPA_ENCRYPTION_hid` | setQuickSetting |
| `QUICK_SETUP_EX` | `index`=apn_index, `pdp_type`, `apn_mode`=apnMode, `profile_name`, `wan_apn`, `ppp_auth_mode`, `ppp_username`, `ppp_passwd`, `ipv6_wan_apn`, `ipv6_ppp_auth_mode`, `ipv6_ppp_username`, `ipv6_ppp_passwd`, `SSID_name`, `SSID_Broadcast`, `Encryption_Mode_hid`, `security_shared_mode`, `WPA_PreShared_Key`=Base64(WPA_PreShared_Key), `wep_default_key`, `WPA_ENCRYPTION_hid` | setQuickSetting4IPv6 |
| `REBOOT_DEVICE` | (none) | restart |
| `RESTORE_FACTORY_SETTINGS` | (none) | restoreFactorySettings |
| `RESULT_RESTORE` | (none) | clearUpdateResult |
| `SET_UPGRADE_NOTICE` | `upgrade_notice_flag` | setUpdateInfoWarning |
| `SetUpgAutoSetting` | `UpgMode`=updateMode, `UpgIntervalDay`=updateIntervalDay, `UpgRoamPermission`=allowRoamingUpdate | setOTAUpdateSetting |
| `SNTP` | `manualsettime`=auto/manual, `sntp_server1_ip`=server, `sntp_server2_ip`=server, `sntp_server3_ip`=server, `sntp_other_server0`=custom, `sntp_other_server1`=custom, `sntp_other_server2`=custom, `timezone`=tz, `DaylightEnabled`=0/1, `time_year`=Y, `time_month`=M, `time_day`=D, `time_hour, time_minute, time_second`=manual time | setSntpSetting |
| `SNTP_Getdatastatic` | (none) | setSNTPDate |
| `SYSLOG` | `syslog_flag`=debug level / "delete", `syslog_mode`=mode | setSysLog |
| `WATCH_DOG_SWITCH` | `net_link_detect_enable` | setWatchDogSetting |

## Read catalogue (every `cmd` the UI sends)

All of these were sent to the router on 2026-12-05 and answered with HTTP 200 JSON. Placeholders
such as `page` or `data_per_page` are filled in by the caller. The status poll (`timerUpdater`) and
`getParams` (`cmd=<any NV name>`, used for `RD`) are described above.

| UI function(s) | `cmd` | `multi_data` | Extra query params |
| --- | --- | --- | --- |
| every set command that needs `AD` (via getParams) | `RD` |  |  |
| checkDefaultPwd | `check_web_psw_security` |  |  |
| getBridgeLanSettings | `bridge_dhcp_lease_time, lte_bridge_lan_state` | 1 |  |
| getStaticIpAddrList, getStaticMacIpAddressList | `current_static_addr_list` |  |  |
| getGeneratedPin | `wifi_ap_pin, m_wifi_ap_pin` | 1 |  |
| getCurretnMAC | `get_user_mac_addr` |  |  |
| getWifiChannel5GInfo | `EX_APLIST_5` |  |  |
| getWifiOptiSetting | `wifi_ap_mode, guest_switch, CountryCode, m_CountryCode, wifi_eacs_enable, wifi_eacs_interval, Channel, m_Channel, wifi_dfs_enable` | 1 |  |
| getWifiProcessStatus | `wlan_process` |  |  |
| getWifiGuestManage | `wifi_ap_mode, guest_switch, guest_acl_mode, guest_access_time` | 1 |  |
| getWifiChannel24GInfo | `EX_APLIST_24` |  |  |
| getBindIPInfo | `host_name_web, mac_addr_web, ip_addr_web, lan_ipaddr, lan_netmask` | 1 |  |
| getWatchDogSetting | `net_link_detect_enable, net_link_detect_url, net_link_detect_time_gap, net_link_detect_ping_times` | 1 |  |
| getWatchDogCheckStatus | `check_watchdog_urlip_valid` | 1 |  |
| getRemoteManagementList | `websRemoteManagementFilters` |  |  |
| getDdnsParams | `DDNS_Enable, DDNS_Mode, DDNSProvider, DDNSAccount, DDNSPassword, DDNS, DDNS_Hash_Value` | 1 |  |
| getMtuInfo | `mtu, tcp_mss` | 1 |  |
| getWifiSwitch | `wifi_ap_mode, guest_switch` | 1 |  |
| getWifiSetting_24G | `wifi_ap_mode, guest_switch, SSID1, SSID2, HideSSID, HideSSID2, NoForwarding, MAX_Access_num, cipher, AuthMode, EncrypType, WPAPSK1_encode, WirelessMode, CountryCode, Channel, wifi_band, wifi_11n_cap, HT_MCS, MAX_Access2_num` | 1 |  |
| getWifiSetting_5G | `wifi_ap_mode, guest_switch, m_SSID, m_SSID2, m_HideSSID, m_HideSSID2, m_NoForwarding, m_MAX_Access_num, cipher, m_AuthMode, m_EncrypType, m_WPAPSK1_encode, m_WirelessMode, m_CountryCode, m_Channel, m_wifi_band, m_wifi_11n_cap, HT_MCS, m_MAX_Access2_num` | 1 |  |
| getWifiSetting_guest | `wifi_ap_mode, guest_switch, SSID2, HideSSID2, NoForwarding2, MAX_Access2_num, cipher, AuthMode2, EncrypType2, WPAPSK2_encode, m_SSID2, m_HideSSID2, m_NoForwarding2, m_MAX_Access2_num, cipher, m_AuthMode2, m_EncrypType2, m_WPAPSK2_encode, MAX_Access_num, m_MAX_Access_num` | 1 |  |
| getSecurityInfo | `AuthMode, passPhrase` | 1 |  |
| getCurrentlyAttachedDevicesInfo | `station_list` |  |  |
| getAttachedCableDevices | `lan_station_list` |  |  |
| getLanguage | `Language, cr_version, wa_inner_version` | 1 |  |
| getNetSelectInfo | `current_network_mode, m_netselect_save, net_select_mode, net_select, ppp_status, modem_main_state` | 1 |  |
| getStatusInfo, getLoginStatus | `loginfo` | 1 |  |
| getCurrentNetwork | `current_network` |  |  |
| getDevicePhoneBooks | `pbm_data_info` |  | `mem_store=1&page=page&data_per_page=data_per_page&orderBy=orderBy&isAsc=isAsc` |
| getSIMPhoneBooks | `pbm_data_info` |  | `mem_store=0&page=page&data_per_page=data_per_page&orderBy=orderBy&isAsc=isAsc` |
| getPhoneBooks | `pbm_data_total` |  | `mem_store=2&page=page&data_per_page=data_per_page&orderBy=orderBy&isAsc=isAsc` |
| getPhoneBookReady | `pbm_init_flag` |  |  |
| getPhoneBooksByGroup | `pbm_data_total` |  | `mem_store=3&pbm_group=group&page=page&data_per_page=data_per_page&orderBy=orderBy&isAsc=isAsc` |
| getConnectionMode | `ConnectionMode` |  |  |
| getApnSettings | `APN_config0, APN_config1, APN_config2, APN_config3, APN_config4, APN_config5, APN_config6, APN_config7, APN_config8, APN_config9, APN_config10, APN_config11, APN_config12, APN_config13, APN_config14, APN_config15, APN_config16, APN_config17, APN_config18, APN_config19, ipv6_APN_config0, ipv6_APN_config1, ipv6_APN_config2, ipv6_APN_config3, ipv6_APN_config4, ipv6_APN_config5, ipv6_APN_config6, ipv6_APN_config7, ipv6_APN_config8, ipv6_APN_config9, ipv6_APN_config10, ipv6_APN_config11, ipv6_APN_config12, ipv6_APN_config13, ipv6_APN_config14, ipv6_APN_config15, ipv6_APN_config16, ipv6_APN_config17, ipv6_APN_config18, ipv6_APN_config19, m_profile_name, profile_name, wan_dial, apn_select, pdp_type, pdp_select, pdp_addr, index, Current_index, apn_auto_config, ipv6_apn_auto_config, apn_mode, wan_apn, ppp_auth_mode, ppp_username, ppp_passwd, dns_mode, prefer_dns_manual, standby_dns_manual, ipv6_wan_apn, ipv6_pdp_type, ipv6_ppp_auth_mode, ipv6_ppp_username, ipv6_ppp_passwd, ipv6_dns_mode, ipv6_prefer_dns_manual, ipv6_standby_dns_manual, apn_num_preset` | 1 |  |
| getSIMPhoneBookCapacity | `pbm_capacity_info` |  | `pbm_location=pbm_sim` |
| getDevicePhoneBookCapacity | `pbm_capacity_info` |  | `pbm_location=pbm_native` |
| getLoginData | `modem_main_state, puknumber, pinnumber, opms_wan_mode, psw_fail_num_str, login_lock_time, diag_sleep_flag` | 1 |  |
| getSMSMessages | `sms_data_total` |  | `page=page&data_per_page=smsCount&mem_store=nMessageStoreType&tags=tags&order_by=orderBy` |
| getSMSDeliveryReport | `sms_status_rpt_data` |  | `page=page&data_per_page=smsCount` |
| getSmsCapability | `sms_capacity_info` |  |  |
| getPinData | `pinnumber, pin_status, puknumber` | 1 |  |
| getLanInfo | `gateway_domain, lan_ipaddr, lan_netmask, mac_address, dhcpEnabled, dhcpStart, dhcpEnd, dhcpLease_hour, wifi_chip1_ssid2_switch_onoff, wifi_chip2_ssid2_switch_onoff, guest_ssid_router_enable, guest_lan_ipaddr, guest_dhcpEnabled, guest_dhcpStart, guest_dhcpEnd, guest_dhcpLease_hour` | 1 |  |
| getSmsSetting | `sms_parameter_info` |  |  |
| checkRestoreStatus | `restore_flag` | 1 |  |
| getWpsInfo | `guest_switch, WscModeOption, m_WscModeOption, AuthMode, wifi_ap_mode, EncrypType, guest_switch, SSID1, SSID2, m_SSID, m_SSID2, m_EncrypType, m_AuthMode, wps_mode, m_wps_mode, WPS_SSID, m_WPS_SSID, wifi_wps_index, m_wifi_wps_index, wifi_ap_pin, m_wifi_ap_pin, AuthMode2, EncrypType2, m_AuthMode2, m_EncrypType2, otherNv.join()` | 1 |  |
| getSleepMode | `sysIdleTimeToSleep` |  |  |
| getSysSecurity | `RemoteManagement, WANPingFilter` | 1 |  |
| getPortForward | `PortForwardEnable, PortForwardRules_0, PortForwardRules_1, PortForwardRules_2, PortForwardRules_3, PortForwardRules_4, PortForwardRules_5, PortForwardRules_6, PortForwardRules_7, PortForwardRules_8, PortForwardRules_9` | 1 |  |
| getSDConfiguration | `sdcard_mode_option, sd_card_state, HTTP_SHARE_STATUS, HTTP_SHARE_CARD_USER, HTTP_SHARE_WR_AUTH, HTTP_SHARE_FILE` | 1 |  |
| getSdMemorySizes | `HTTPSHARE_GETCARD_VALUE` |  |  |
| checkUploadFileStatus | `CheckUploadFileStatus` |  |  |
| getQuickSettingInfo | `pdp_type, ipv6_pdp_type, wifi_ap_mode, SSID1, HideSSID, AuthMode, WscModeOption, ppp_status, apn_index, ipv6_apn_index, ipv6_APN_index, m_profile_name, apn_mode, WPAPSK1_encode, APN_config0, APN_config1, APN_config2, APN_config3, APN_config4, APN_config5, APN_config6, APN_config7, APN_config8, APN_config9, APN_config10, APN_config11, APN_config12, APN_config13, APN_config14, APN_config15, APN_config16, APN_config17, APN_config18, APN_config19, ipv6_APN_config0, ipv6_APN_config1, ipv6_APN_config2, ipv6_APN_config3, ipv6_APN_config4, ipv6_APN_config5, ipv6_APN_config6, ipv6_APN_config7, ipv6_APN_config8, ipv6_APN_config9, ipv6_APN_config10, ipv6_APN_config11, ipv6_APN_config12, ipv6_APN_config13, ipv6_APN_config14, ipv6_APN_config15, ipv6_APN_config16, ipv6_APN_config17, ipv6_APN_config18, ipv6_APN_config19` | 1 |  |
| getPortFilter | `IPPortFilterEnable, DefaultFirewallPolicy, IPPortFilterRules_0, IPPortFilterRules_1, IPPortFilterRules_2, IPPortFilterRules_3, IPPortFilterRules_4, IPPortFilterRules_5, IPPortFilterRules_6, IPPortFilterRules_7, IPPortFilterRules_8, IPPortFilterRules_9, IPPortFilterRulesv6_0, IPPortFilterRulesv6_1, IPPortFilterRulesv6_2, IPPortFilterRulesv6_3, IPPortFilterRulesv6_4, IPPortFilterRulesv6_5, IPPortFilterRulesv6_6, IPPortFilterRulesv6_7, IPPortFilterRulesv6_8, IPPortFilterRulesv6_9` | 1 |  |
| getUpnpSetting | `upnpEnabled` | 1 |  |
| getDmzSetting | `DMZEnable, DMZIPAddress` | 1 |  |
| getDeviceInfo | `wifi_onoff_state, guest_switch, wifi_chip1_ssid2_max_access_num, m_SSID2, wifi_chip2_ssid2_max_access_num, wifi_chip1_ssid1_wifi_coverage, m_ssid_enable, imei, network_type, rssi, rscp, lte_rsrp, imsi, sim_imsi, cr_version, wa_version, hardware_version, web_version, wa_inner_version, wifi_chip1_ssid1_max_access_num, wifi_chip1_ssid1_ssid, wifi_chip1_ssid2_ssid, wifi_chip1_ssid1_auth_mode, wifi_chip1_ssid1_password_encode, wifi_chip2_ssid1_ssid, wifi_chip2_ssid2_ssid, wifi_chip2_ssid1_auth_mode, m_HideSSID, wifi_chip2_ssid1_password_encode, wifi_chip2_ssid1_max_access_num, lan_ipaddr, mac_address, msisdn, LocalDomain, wan_ipaddr, static_wan_ipaddr, ipv6_wan_ipaddr, ipv6_pdp_type, pdp_type, opms_wan_mode, ppp_status, Z_rssi, Z_rscp, Z_rsrp, Z_rsrq, ZCELLINFO_band, wifi_chip1_ssid1_switch_onoff, wifi_chip2_ssid1_switch_onoff, wifi_chip1_ssid2_switch_onoff, wifi_chip2_ssid2_switch_onoff, wan_lte_ca, lte_ca_pcell_bandwidth, lte_ca_pcell_band, lte_ca_scell_bandwidth, lte_ca_scell_band` | 1 |  |
| getPortMap | `PortMapEnable, PortMapRules_0, PortMapRules_1, PortMapRules_2, PortMapRules_3, PortMapRules_4, PortMapRules_5, PortMapRules_6, PortMapRules_7, PortMapRules_8, PortMapRules_9` | 1 |  |
| getTrafficAlertInfo | `data_volume_limit_switch, data_volume_limit_unit, data_volume_limit_size, data_volume_alert_percent, monthly_tx_bytes, monthly_rx_bytes, monthly_time` | 1 |  |
| getDlnaSetting | `dlna_language, dlna_name, dlna_share_audio, dlna_share_video, dlna_share_image, dlna_scan_state, sd_card_state, sdcard_mode_option, dlna_rescan_end` | 1 |  |
| getNetworkUnlockTimes | `unlock_nck_time` |  |  |
| getUpdateInfoWarning | `upgrade_notice_flag` |  |  |
| getAPStationBasic, refreshAPStationStatus | `wifi_sta_connection, ap_station_mode, mesh_switch` | 1 |  |
| getHotspotList | `wifi_profile, wifi_profile1, wifi_profile2, wifi_profile3, wifi_profile4, wifi_profile5, wifi_profile_num` | 1 |  |
| getSearchHotspotList | `scan_finish, EX_APLIST, EX_APLIST1` | 1 |  |
| getOpMode | `opms_wan_mode, loginfo, ppp_status, ipv6_pdp_type, pdp_type` | 1 |  |
| getPppoeParams | `pppoe_username, pppoe_password, pppoe_dial_mode, ppp_status, static_wan_ipaddr, static_wan_netmask, static_wan_gateway, static_wan_primary_dns, static_wan_secondary_dns, dhcp_wan_status, static_wan_status, mesh_switch, mesh_role, web_mesh_guide_status` | 1 |  |
| getSntpParams | `sntp_year, sntp_month_temp, sntp_day, sntp_hour, sntp_minute, sntp_second, sntp_time_set_mode, sntp_server_list1, sntp_server_list2, sntp_server_list3, sntp_server_list4, sntp_server_list5, sntp_server_list6, sntp_server_list7, sntp_server_list8, sntp_server_list9, sntp_server_list10, sntp_server0, sntp_server1, sntp_server2, sntp_other_server0, sntp_other_server1, sntp_other_server2, sntp_timezone, sntp_dst_enable, ppp_status, opms_wan_mode, syn_done` | 1 |  |
| getUrlFilterList | `websURLFilters` |  |  |
| getWdsInfo | `wifi_wds_mode, wifi_wds_ssid, wifi_wds_AuthMode, wifi_wds_EncrypType, wifi_wds_WPAPSK1, wifi_ap_mode` | 1 |  |
| getSyslogInfo | `syslog_mode, debug_level` | 1 |  |
| getTR069Config | `tr069_ServerURL, tr069_CPEPortNo, tr069_ServerUsername, tr069_ServerPassword, tr069_ConnectionRequestUname, tr069_ConnectionRequestPassword, wan_ipaddr, tr069_PeriodicInformEnable, tr069_PeriodicInformInterval, tr069_CertEnable, tr069_PeriodicInformTime` | 1 |  |
| getVoipSettings | `voip_sip_outbound_enable, voip_sip_outbound_server, voip_sip_outbound_port, voip_sip_stun_enable, voip_sip_stun_server, voip_sip_register_time, voip_sip_port, voip_sip_rtp_port_min, voip_sip_rtp_port_max` | 1 |  |
| getVoipUserDetails | `voip_sip_register_server1, voip_sip_domain1, voip_sip_realm1, voip_sip_proxy_enable1, voip_sip_proxy_server1, voip_account_display_account1, voip_account_auth1, voip_account_password1, voip_user1_register_status` | 1 |  |
| getVoipUserRegisterStatus | `voip_user1_register_status` |  |  |
| getVoipAdvancedSettings | `voip_sip_t38_enable1, voip_sip_dtmf_method, voip_sip_encoder1, voip_sip_vad_enable1, voip_sip_cng_enable1` | 1 |  |
| getVoipSupplementaryService | `voip_forwarding_model, voip_forwarding_uri1, voip_not_disturb_enable, voip_call_waiting_in_enable` | 1 |  |
| getMacFilterInfo | `ACL_mode, wifi_mac_black_list, wifi_hostname_black_list, wifi_ap_mode, user_ip_addr` | 1 |  |
| getFastbootSetting | `mgmt_quicken_power_on, need_hard_reboot` | 1 |  |
| childGroupList | `childGroupList` |  |  |
| getSiteWhiteList | `site_white_list` |  |  |
| getTimeLimited | `time_limited` |  |  |
| getHostNameList | `hostNameList` |  |  |
| getTsw | `web_wake_switch, web_sleep_switch, web_wake_time, web_sleep_time` | 1 |  |
| getSysTimeMode | `systime_mode` |  |  |
| getParams | `nv` |  |  |
| getNewVersionState, getMandatory | `new_version_state` |  |  |
| getUpgradeResult | `upgrade_result` |  |  |
| getCurrentUpgradeState | `current_upgrade_state` |  |  |
| getPackSizeInfo | `pack_size_info` |  |  |
| dmUpdatePackageExit | `dm_update_package_file_exist` |  |  |
| getNewVersionInfo | `update_info` |  |  |
| getUserChoice | `if_has_select` |  |  |
| getOTAUpdateSetting | `GetUpgAutoSetting` |  |  |
| getSignalStrength | `network_type, rssi, rscp, lte_rsrp, Z_rssi, Z_rscp, Z_rsrp, Z_rsrq, wan_lte_ca, lte_ca_pcell_bandwidth, lte_ca_pcell_band, lte_ca_scell_bandwidth, lte_ca_scell_band, ZCELLINFO_band` | 1 |  |
| getOTAlastCheckTime | `dm_last_check_time` | 1 |  |
| getOTASuccessTime | `dm_update_successful_time` | 1 |  |
| getDHCPStaticAddressRules | `mac_ip_status` | 1 |  |
| getCurrentlyLimitGuestSSID | `wifi_mac_forbidden_list` |  |  |
| getWifiModuleSwitchStatus | `queryWiFiModuleSwitch` |  |  |
| getWifiAccessPointInfo | `queryAccessPointInfo` |  |  |
| getWifiWpsStatus | `queryWpsStatus` |  |  |
| getWifiChipAdvanceInfo, getStationAccessedTimeSpan | `queryWiFiChipAdvancedInfo` |  |  |
| getWifiStationList | `queryStationList` |  |  |
| getWifiCoverageInfo | `queryWiFiCoverage` |  |  |
| getDeviceAccessControlList | `queryDeviceAccessControlList` |  |  |
| queryChannelScanResult24G | `queryChannelScanResult` |  | `ChipIndex=0` |
| queryChannelScanResult50G | `queryChannelScanResult` |  | `ChipIndex=1` |
| getChannelScanStatus | `queryChannelScanStatus` |  |  |
| getAutoOptimizeWiFiChannelStatus | `queryAutoOptimizeWiFiChannelStatus` |  |  |
| getGuestApAccessLimitation | `queryGuestHotspotAccessLimitation` |  |  |
| getDfsEaseSetting | `wifi_eacs_enable, wifi_dfs_enable` | 1 |  |
| getCircleLightSwitch | `circle_led_light, body_led_breath` | 1 |  |
| getUserIPAddr | `user_ip_addr` | 1 |  |
| getWifiZigbeeInfo | `wifi_acs_disable_ch_for_zb_flag, zigbee_channel` | 1 |  |
| getMeshGraphLockStatus | `topo_lock` | 1 |  |
| getMeshHistoryConnectedDevices | `mesh_cap_bind_re_list` | 1 |  |
| getMeshNetworkStatus | `mesh_switch, mesh_role, cr_version, web_version, wifi_chip1_ssid1_ssid, wifi_start_mode, wifi_mesh_deployed, wifi_lbd_enable` | 1 |  |
| getCurrentlyMeshNetworkDevicesInfo | `wifi_mesh_device_list` |  |  |
| getCurrentlyMeshNetworkVersionInfo | `master_device_information, slaver_device_information_1, slaver_device_information_2, slaver_device_information_3, slaver_device_information_4` | 1 |  |
| getCurrentlyMeshNetworkGraphMacInfo | `wifi_mesh_topo_graph_list` |  |  |
| getMeshProcessingStatus | `mesh_switch_status` | 1 |  |
| getSearchHotspotListWithoutScanFinish | `EX_APLIST, EX_APLIST1, EX_APLIST2, EX_APLIST3` | 1 |  |
| getWifiMeshGuestSwitch | `mesh_guest_ssid_enable` | 1 |  |
| getCurrentlyGuestSSIDAttachedDevicesInfo | `station_list_guestssid` |  |  |
| getCurrentlyMeshGuestSSIDAttachedDevicesInfo | `guest_mesh_station_list` |  |  |

## Not covered

- VoIP, TR-069, WDS and AP-station (Wi-Fi as WAN) functions exist in `service.js` and their reads
  answer, but the MF282+ menu has no pages for them; their setters (`setVoip*`, `setTR069Configuration`,
  `setWDS`) only pass through whatever the caller supplies, so their `goformId`s are unknown.
- Multipart upload bodies for `/cgi-bin/upload.cgi` and `/cgi-bin/upload_settings.cgi` were not
  captured.
- Write commands were taken from the UI source and not replayed against the router.
