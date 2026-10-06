# Robot Bubble copy

Settled in "What does the Robot say?" (`docs/wayfinder/tickets/017-bubble-copy.md`). This is the source for the app's string resources (`en`, `zh-Hant`).

## Voice

- Cheerful, brief and helpful, like a small co-pilot. Never nagging or guilt-tripping.
- **Short**: at most about 42 characters in English or 22 in Chinese per line, and at most 2 lines per Bubble.
- **繁中**: written Chinese (書面語) with a light, friendly tone, readable in both Hong Kong and Taiwan.
- No emoji except 🎉 on Reset.

## Placeholders

| Placeholder | Example |
|---|---|
| `{provider}` | Claude, Codex |
| `{window}` | 5h, Week, Week · Sonnet (the Card labels; 繁中: 5小時, 本週) |
| `{pct}` | 42 |
| `{resetIn}` | 2h 10m / 2小時10分 |
| `{resetAt}` | Tue 7pm / 週二 19:00 |
| `{threshold}` | 90 |
| `{age}` | 75m / 75分鐘 |
| `{other}` | the other shown Provider (Connected and not hidden in the tray) |

## Selection rules

- An **event** line always beats idle chatter. If several events land together, show the most important: Alert, then Reset, then +10%, then Connected.
- **Idle chatter** picks a random line for the current Mood, never the line shown last time. Every third idle Bubble is a **weekly reminder** instead, because Mood ignores weekly Windows.
- **Hover** always shows the status summary, one line per shown Provider (Connected and not hidden). Bubbles and Mood use the same set of Providers; events from hidden Providers produce no Bubble.

## 1. Hover — status summary

| Case | English | 繁中 |
|---|---|---|
| Per Provider line | `{provider} {window} {pct}% · resets in {resetIn}` | `{provider} {window} {pct}% · {resetIn}後重置` |
| Window already reset | `{provider} {window} fresh — 0%` | `{provider} {window} 已重置 — 0%` |
| Codex older than 60 min (extra line) | `Codex seen {age} ago — other devices may be missing` | `Codex {age}前更新，其他裝置的用量可能未計入` |

## 2. Events

| Event | English | 繁中 |
|---|---|---|
| +10% step (every Window, 5h and weekly) | `{provider} {window} just hit {pct}%.` | `{provider} {window} 剛到 {pct}%。` |
| Alert threshold crossed | `Heads up! {provider} {window} passed {threshold}%.` | `注意！{provider} {window} 已超過 {threshold}%。` |
| Reset | `{provider} {window} reset — fresh quota! 🎉` | `{provider} {window} 已重置，額度回滿！🎉` |
| Provider newly Connected | `Hi! I can see your {provider} usage now.` | `你好！我現在看得到你的 {provider} 用量了。` |
| Claude Code logged out | `Claude Code looks logged out — run /login.` | `Claude Code 好像登出了，請執行 /login。` |
| No data (sleeping) | `Zzz… wake me when you use Claude or Codex.` | `Zzz… 用 Claude 或 Codex 時再叫醒我。` |

## 3. Idle chatter, every 15 minutes by default

### Chill (5h < 50%)

| English | 繁中 |
|---|---|
| `All good — {provider} {window} at {pct}%.` | `一切順利 — {provider} {window} {pct}%。` |
| `Plenty of room. Go build something!` | `額度充足，放心開工！` |
| `Cruising along. I'll keep watch.` | `運作順暢，我幫你看著。` |
| `Good pace. Stretch break?` | `節奏不錯，起來伸展一下？` |

### Sweat (50–80%)

| English | 繁中 |
|---|---|
| `Getting warm: {provider} {window} {pct}%.` | `有點熱了：{provider} {window} {pct}%。` |
| `Past halfway — resets in {resetIn}.` | `已過一半，{resetIn}後重置。` |
| `Maybe batch the small asks?` | `小問題可以合併一起問？` |
| `{other} has room if you need it.` *(only if `{other}` is under 50%)* | `需要的話，{other} 還有餘額。` |

### Panic (≥ 80%)

| English | 繁中 |
|---|---|
| `Running hot! {pct}% — resets in {resetIn}.` | `快爆了！{pct}%，{resetIn}後重置。` |
| `Save the big tasks for after {resetAt}?` | `大任務留到 {resetAt} 之後？` |
| `Switch to {other} for a bit?` *(only if `{other}` is under 80%)* | `先轉用 {other} 一陣？` |

### Weekly reminder (every third idle Bubble)

| English | 繁中 |
|---|---|
| `This week: {provider} {pct}% used, resets {resetAt}.` | `本週：{provider} 已用 {pct}%，{resetAt} 重置。` |
| `Weekly {provider} is at {pct}% — pace yourself.` *(when ≥ 70%)* | `{provider} 本週已用 {pct}%，留意節奏。` |


## 4. Claude data source: reminders, notices and consent

Added by "How should QuotaBot get Claude Usage after polling signed out the CLI?". These lines are notices and dialogs as well as Bubbles. `{age}` uses the Card duration form.

| Where | English | 繁中 |
|---|---|---|
| Card hint and Strip ⏳ tooltip (polling off, Snapshot > 60 min) | `Numbers may be out of date. Turn on Claude usage polling, or run /usage in Claude Code.` | `數字可能已過時。可開啟 Claude 用量輪詢，或在 Claude Code 執行 /usage。` |
| Card notice (no Snapshot, polling on) | `Waiting for Claude usage…` | `正在等待 Claude 用量…` |
| Card notice (no Snapshot, polling off) | `No Claude usage yet. Turn on Claude usage polling, or run /usage in Claude Code.` | `尚未有 Claude 用量。可開啟 Claude 用量輪詢，或在 Claude Code 執行 /usage。` |
| Card hint link text | `Turn on polling…` | `開啟輪詢…` |
| Robot reminder Bubble (≤ once per 24 h) | `My Claude numbers are {age} old — turn on usage polling in the tray?` | `我的 Claude 數字已是{age}前的了，要在系統匣開啟用量輪詢嗎？` |
| First-run tray balloon (once) | `QuotaBot shows Claude numbers from Claude Code's cache, which only updates when Claude Code checks usage. For live numbers, turn on Claude usage polling in the tray.` | `QuotaBot 從 Claude Code 的快取顯示 Claude 數字，只會在 Claude Code 查詢用量時更新。如需即時數字，請在系統匣開啟 Claude 用量輪詢。` |
| Notice: polling on, CLI signed out (pre-check) | `Claude Code CLI isn't signed in — run claude, then /login. (Desktop sign-in is separate.)` | `Claude Code CLI 未登入，請執行 claude 再輸入 /login（Desktop 的登入是分開的）。` |
| Notice: polling blocked (an interrupted check couldn't be confirmed) | `Claude usage polling is paused: QuotaBot couldn't confirm the Claude Code CLI sign-in after an interrupted check. It will try again next start.` | `Claude 用量輪詢已暫停：上次檢查中斷後，QuotaBot 未能確認 Claude Code CLI 的登入狀態，下次啟動時會再檢查。` |
| Notice: polling on, CLI not found | `Claude Code CLI not found — polling is paused.` | `找不到 Claude Code CLI，輪詢已暫停。` |
| Toast and notice: polling auto-disabled (post-check) | `Claude usage polling was turned off: the Claude Code CLI got signed out while QuotaBot checked usage. Sign in again with /login — the Desktop app isn't affected.` | `已關閉 Claude 用量輪詢：QuotaBot 查詢用量時 Claude Code CLI 被登出了。請用 /login 重新登入，Desktop 應用程式不受影響。` |
| Consent dialog title | `Turn on Claude usage polling?` | `開啟 Claude 用量輪詢？` |
| Consent dialog body, paragraph 1 | `QuotaBot will run your Claude Code CLI (claude -p "/usage") at most every {minutes} minutes to refresh your plan usage. It uses Claude Code's own sign-in and network settings — QuotaBot never sees your credentials.` | `QuotaBot 會每 {minutes} 分鐘最多執行一次你的 Claude Code CLI（claude -p "/usage"）以更新方案用量。它使用 Claude Code 自身的登入及網絡設定，QuotaBot 不會接觸你的憑證。` |
| Consent dialog body, paragraph 2 | `Known risk: a Claude Code bug (#95822) can occasionally sign the CLI out during this check. If that happens, QuotaBot turns polling off and tells you; sign in again with /login. Claude Desktop and VS Code sign-ins are not affected.` | `已知風險：Claude Code 的一個錯誤（#95822）偶爾會令 CLI 在檢查期間被登出。如發生，QuotaBot 會自動關閉輪詢並通知你，請用 /login 重新登入。Claude Desktop 及 VS Code 的登入不受影響。` |
| Consent buttons | `Turn on` / `Cancel` | `開啟` / `取消` |
