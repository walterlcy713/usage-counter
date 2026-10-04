---
id: 012
title: Is shipping v1 unsigned still acceptable?
labels: [wayfinder:grilling]
parent: map
status: open
assignee:
blocked_by: []
---

## Question

"What is QuotaBot's product shape?" decided to ship v1 unsigned, with the README explaining SmartScreen. "Can a Velopack-installed WPF app do toasts, start-with-Windows and auto-update?" found that Windows 11 Smart App Control blocks unsigned apps outright with no per-app override. It also found that SmartScreen reputation resets on every unsigned release. Is unsigned v1 still acceptable? Alternatives: sign from v1 with Azure Artifact Signing (US$9.99/month, supported by Velopack) or another signing route; ship unsigned but document the Smart App Control limitation; or sign only once there are users.
