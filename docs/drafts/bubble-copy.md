# DRAFT — Robot Bubble copy

Draft for "What does the Robot say?" (`docs/wayfinder/tickets/017-bubble-copy.md`). Edit freely. Once settled, this becomes the app's string resources (`en`, `zh-Hant`).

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
| `{other}` | the other Connected Provider |

## Selection rules

- An **event** line always beats idle chatter. If several events land together, show the most important: Alert, then Reset, then +10%, then Connected.
- **Idle chatter** picks a random line for the current Mood, never the line shown last time. Every third idle Bubble is a **weekly reminder** instead, because Mood ignores weekly Windows.
- **Hover** always shows the status summary, one line per Connected Provider.

## 1. Hover — status summary

| Case | English | 繁中 |
|---|---|---|
| Per Provider line | `{provider} {window} {pct}% · resets in {resetIn}` | `{provider} {window} {pct}% · {resetIn}後重置` |
| Window already reset | `{provider} {window} fresh — 0%` | `{provider} {window} 已重置 — 0%` |
| Codex older than 60 min (extra line) | `Codex seen {age} ago — other devices may be missing` | `Codex {age}前更新，其他裝置的用量可能未計入` |

## 2. Events

| Event | English | 繁中 |
|---|---|---|
| +10% step (any Window) | `{provider} {window} just hit {pct}%.` | `{provider} {window} 剛到 {pct}%。` |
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

## Open questions (in the chat)

1. 繁中 voice: written Chinese (書面語) or colloquial Cantonese (廣東話)?
2. Fire the +10% event for weekly Windows too, or only the 5-hour Window?
