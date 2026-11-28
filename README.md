# Pomo

**A small, calm focus timer for Windows.**

Pomo is a Pomodoro-style timer and stopwatch that helps you focus on one thing at a time and see where your day went.

## Why Pomo?

It is easy to sit down to work and lose track of time. Many timer apps feel busy, disappear behind other windows, or forget what you were doing once the time is up.

Pomo solves this in a simple way:

| The problem | How Pomo helps |
| --- | --- |
| "What was I working on?" | Every timer has a name. |
| "I need a few more minutes." | Add time to the same timer with one click. |
| "I didn't notice the timer ended." | A small floating window appears and alerts you. |
| "The timer got in my way." | Close the app and it keeps running quietly in the system tray. |
| "Where did my day go?" | A timeline shows what you focused on, and when. |

## Assets

Get the app here.

| File | Works on | |
| --- | --- | --- |
| **Pomo.exe** | Windows 10 and 11 (64-bit) | [**Download**](release/Pomo.exe?raw=true) |

There is nothing to install. Download the file and double-click it.

> Windows may show a "Windows protected your PC" message because the app is not code-signed. Click **More info**, then **Run anyway**.

## How to use

### Timers

1. Type what you want to focus on.
2. Pick the minutes.
3. Press **Start timer**.

When time is up, add **+5**, **+10** or **+15** minutes, or press **Done**.

### Stopwatch

1. Open **Stopwatch** from the bottom bar.
2. Type a name for what you are doing.
3. Press **Start**. Press **Finish** when you are done.

### History

Open **History** to see your day as a timeline, with the total time spent on each task. Use the arrows to look at earlier days.

### Floating widget

A small timer that stays on top of your other windows.

- Drag it anywhere.
- Resize it from its edges or corners.
- Double-click it to open Pomo.

### System tray

Closing the window does not stop your timers. Click the Pomo icon in the tray to open it again. To exit, right-click the icon and choose **Quit**.

## Privacy

Your timers and history stay on your computer. No account is needed.

## Build it yourself

Run this in the project folder:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -Run
```
