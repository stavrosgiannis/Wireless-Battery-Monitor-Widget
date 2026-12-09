# Device fixtures

One JSON file per model and protocol, `<Vendor>/<model>.json`. `ProtocolFixtureTests` runs every case of
every file through the protocol named by the device table entry (vendor id + product id + collection), so a
new model is tested by adding its file, without new test code.

```json
{
  "model": "Arctis Nova Pro Wireless",
  "vendorId": "1038",
  "productId": "12E0",
  "usagePage": "FFC0",
  "usage": "0001",
  "reportLength": 64,
  "source": "where the bytes come from (capture by a user in issue #…, HeadsetControl, own device)",
  "cases": [
    {
      "name": "online, 6 of 8, not charging",
      "request": "06B0",
      "reply": "06B0000000000600000000000000000008",
      "offline": false,
      "percent": 75,
      "charging": false,
      "extra": [ { "kind": "ChargingSlot", "percent": 50, "charging": true } ]
    }
  ]
}
```

- Ids and usages are hex. `reply` is hex and is padded with zeros to `reportLength`.
- `request` (optional) is the status request the protocol must send, compared byte for byte.
- A protocol with several queries uses `requests` and `replies` (lists, one per query, in order). Fewer replies
  than queries are allowed only when the last one ends the reading early (`HidQuery.StopIf`, e.g. "headset off").
- Replies are written as hidapi returns them, i.e. without the leading zero report id Windows adds for devices
  without numbered reports (the reader drops it before decoding, see `HidReport.Normalize`).
- `offline: true` means the protocol must report no device; `percent`, `charging` and `extra` are then left out.
- `charging` may be `null` when the device can't tell. `extra` lists every extra battery (empty or left out: none).
- Captures from users must not contain serial numbers: keep only the report bytes.
