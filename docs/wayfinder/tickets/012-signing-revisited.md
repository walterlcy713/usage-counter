---
id: 012
title: Is shipping v1 unsigned still acceptable?
labels: [wayfinder:grilling]
parent: map
status: closed
assignee: Walter
blocked_by: []
---

## Question

"What is QuotaBot's product shape?" decided to ship v1 unsigned, with the README explaining SmartScreen. "Can a Velopack-installed WPF app do toasts, start-with-Windows and auto-update?" found that Windows 11 Smart App Control blocks unsigned apps outright with no per-app override. It also found that SmartScreen reputation resets on every unsigned release. Is unsigned v1 still acceptable? Alternatives: sign from v1 with Azure Artifact Signing (US$9.99/month, supported by Velopack) or another signing route; ship unsigned but document the Smart App Control limitation; or sign only once there are users.

## Context

- Walter, 2026-10-05: v1 ships **unsigned**. Whether to apply to SignPath Foundation afterwards is pending; he wanted its terms first.
- **SignPath Foundation terms** (https://signpath.org/terms, read 2026-10-05):
  - **Eligibility**
    - An OSI license without commercial dual-licensing. MIT qualifies.
    - The project is actively maintained and already has releases, so unsigned v1 comes first anyway.
    - No proprietary components, and no malware or PUP.
    - Not a hacking tool.
  - **Builds**
    - Only binaries built automatically from the project's own source, traceable to the repo. In practice this means a GitHub Actions build.
    - Product name and version metadata must be set.
  - **Publisher**: the certificate belongs to **SignPath Foundation**, so Windows shows "SignPath Foundation" as publisher, not Walter or QuotaBot.
  - **Team and security**
    - MFA on SignPath and the repository.
    - Defined Author, Reviewer and Approver roles. It is unclear whether one solo maintainer may hold all three.
  - **Obligations**
    - A code-signing policy on the homepage, with SignPath attribution, team roles and a privacy statement.
    - Disclosed data collection with opt-out. QuotaBot has none.
    - Warnings for system changes. Relevant: Startup shortcut, spawning `claude`.
    - Uninstall support.
  - **Risk**: SignPath may pause or terminate without notice, and may revoke certificates, even retroactively.
  - **Cost**: free.

## Resolution

Walter, 2026-10-05: **v1 ships unsigned**, with a README section on SmartScreen "Run anyway" and the Smart App Control limitation. Whether and how to sign after v1 (SignPath Foundation versus alternatives) is deferred until v1 is out. The terms above are kept for that decision.
