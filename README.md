<div align="center">

# VH Janitor

**Frees disk space and quiets the apps you aren't using. One small Windows app that works entirely on your PC.**

![Windows 11, 64-bit](https://img.shields.io/badge/Windows%2011-64--bit-1b1f22?style=flat-square) ![No internet code](https://img.shields.io/badge/internet%20code-none-3fc97b?style=flat-square) ![Early test version](https://img.shields.io/badge/status-early%20test%20version-ff9a3c?style=flat-square) ![Free for noncommercial use](https://img.shields.io/badge/licence-noncommercial-8fd8ec?style=flat-square)

[Install](#install) · [What it does](#what-it-does) · [Is it safe?](#is-it-safe) · [How it works](#how-it-works) · [Test results](#test-results) · [Build it](#build-it)

![VH Janitor turning on, shrinking files, checking duplicates and pausing unused apps](docs/demo.gif)

*The real app, recorded on sample files in Windows Sandbox. Sped-up parts say so. [Watch it as a video](docs/demo.mp4).*

</div>

> [!WARNING]
> **This is an early test version. Keep a backup of anything you can't afford to lose.** It has only been tested in Windows Sandbox, not on ordinary PCs. [What could go wrong](SAFETY.md).

## Install

Paste this into PowerShell:

```powershell
$d = "$env:TEMP\vhj-$(Get-Random)"; mkdir $d | Out-Null; iwr https://github.com/noobsmoker/VH-Janitor/releases/latest/download/VHJanitor.exe -OutFile "$d\VHJanitor.exe" -UseBasicParsing -ErrorAction Stop; & "$d\VHJanitor.exe"
```

Or [download VHJanitor.exe](https://github.com/noobsmoker/VH-Janitor/releases/latest/download/VHJanitor.exe) and double-click it.

1. If Windows warns about an unknown publisher, click **More info**, then **Run anyway**. The app isn't signed yet.
2. Click **Yes** when Windows asks for permission.
3. The app opens, **turned off**. Nothing changes until you click **Turn on** and confirm.

It then starts each time you sign in. Closing the window tucks it into the tray by the clock. To update, install the new version over the old one. To remove it, use **Settings > Apps** in Windows, which offers to return your files to full size first.

## What it does

![The VH Janitor window, with its parts numbered](docs/window-guide.png)

| | Part | What it shows |
|---|---|---|
| **1** | On and off | The light is green when the app is on and red when it's off. **Decompress all** returns every shrunk file to full size |
| **2** | Your drive | Orange is space won by shrinking, and blue is duplicates |
| **3** | Four helpers | Each has its own switch or total. You can use one without the others |
| **4** | Working on | The current job, with **Pause** and three speeds |
| **5** | Recent work | Everything it did, each with **Undo** |
| **6** | Resting apps | What is frozen or slowed now, each with a button to wake it |
| **7** | Status lights | Work, space, checks and the Recycle Bin. Point at anything and the bottom line explains it |

### The four helpers

| Helper | What happens | At first |
|---|---|---|
| 🟧 **Shrunk files** | Compresses files unchanged for 30 days. They still open normally, even without this app | On with the app |
| 🟦 **Duplicates** | Finds exact copies in your own folders. One always stays, and the extras go to the Recycle Bin | Off |
| 🟩 **Frozen apps** | Pauses an app you haven't used for 30 minutes. It wakes when your mouse reaches it | On with the app |
| 🟪 **Slowed apps** | Unused chat and email apps, and unfamiliar programs that look safe, use less power. They keep running, so messages can still arrive | On with the app |

### Four looks

![The same window in its four looks: Night console, Old Windows, Clear and Desk instrument](docs/looks.png)

## Is it safe?

It's built so that a mistake costs you a saving, not a file. An original is never compressed in place:

```mermaid
flowchart LR
    A[Your file] --> B[Copy it]
    B --> C[Shrink the copy]
    C --> D{Same content, dates<br>and permissions?}
    D -- No --> X[Delete the copy.<br>Your file is untouched]
    D -- Yes --> E{Has the original<br>changed meanwhile?}
    E -- Yes --> X
    E -- No --> F[Swap it in,<br>in one step]
```

**It leaves these alone:**

- Windows' own files, databases, mailboxes and virtual disks
- Encrypted files, online-only files, and files in use
- Programs and games, unless you tick them in Settings
- Any folder you add to **Folders to leave alone** in Settings, and everything inside it
- Photos (JPEG), MP3s, most videos and ZIP files, which are already compressed

**It never freezes** Windows, security, accessibility or backup programs. Apps that are playing sound, in a call, or hard at work stay awake.

### Your privacy

| Question | Answer |
|---|---|
| Does it go online? | No. It contains no internet code, accounts, tracking or automatic updates |
| What does it store? | Settings, a history of its work, and which apps you use at which times |
| Where? | `C:\ProgramData\VHJanitor` on your PC |
| Can I clear it? | **Forget what it learned** in Settings clears the learning. After uninstalling, you can delete the folder |

## How it works

### Shrinking

It uses the compression built into Windows, so Windows itself reads the files afterwards. If you edit one, it goes back to full size. Files you haven't opened or changed for about six months get Windows' strongest setting, which saves more but takes longer to apply. Each file is sampled first and skipped if it would save less than about 10%.

The work runs in a separate process at the lowest priority. It waits until you've been away for a minute, unless the disk is nearly full, and it doesn't shrink files on battery.

| Speed | Most it may use of the whole processor |
|---|---|
| Quiet | 1% |
| Normal | 5% |
| Fast | 10% |

### Duplicates

```mermaid
flowchart LR
    A[Two files look alike] --> B{Every byte<br>the same?}
    B -- No --> K[Keep both]
    B -- Yes --> C{In a project or backup<br>folder, or a program part?}
    C -- Yes --> K
    C -- No --> D[Shrink the extra copy]
    D --> E[Recycle Bin]
    E --> F[Undo puts it back<br>while it's there]
```

The first time, you see the list and untick anything you want to keep. Your own Recycle Bin settings decide when copies are deleted for good. Space comes back when they leave the bin.

### Frozen and slowed apps

```mermaid
flowchart LR
    A[Awake] -- "listed app,<br>unused for 30 minutes" --> F[Frozen]
    A -- "chat, email or learned app,<br>unused for 30 seconds<br>to 10 minutes, by habit" --> S[Slowed]
    F -- "your mouse, a click,<br>or a window switch" --> B[Awake again]
    S -- "you use it,<br>or it plays sound" --> B
```

A frozen app uses no processor time, and Windows can lend its memory to other apps. If VH Janitor crashes, Windows wakes everything by itself. 40 common apps are frozen by default, and 14 chat and email apps are slowed. You can choose for each app in Settings.

### Learning

Everything here runs on your PC, and you can turn it off.

- **When you use each app.** Three small methods guess which apps you'll need in the next hour. A guess only counts once it has beaten a simple rule on your own PC. Then it can make an app wait longer, or less, before it freezes.
- **How much you use it.** After a week, an app you rarely touch slows down after about 30 seconds, and one you use most of the day waits about 10 minutes.
- **Background programs.** Updaters and other programs with no window can be slowed after the same week of watching. They are never frozen because of what was learned.
- **Apps it doesn't know.** An unfamiliar app has to earn each step, and drops back if it causes trouble. Anything that looks like security, backup, medical or messaging software is left for you to decide.

```mermaid
flowchart LR
    A[Watch<br>7 days or more] --> B[Slow it down] --> C[Freeze for up<br>to 5 minutes] --> D[Freeze normally]
    C -. trouble .-> B
    B -. trouble .-> A
```

More detail: [how it's built](docs/DESIGN.md).

## Test results

All of this ran in **Windows Sandbox, on sample files and made-up apps**. [Full results and gaps](docs/TESTING.md).

| Question | Result |
|---|---|
| Do shrunk files stay the same? | All 225 were identical, including after forced stops |
| What if the disk vanishes partway? | 32 interruptions, split between shrinking, stronger compression and Undo. No damaged files |
| Is the savings estimate honest? | It said 18.3 MB. The real saving was 18.1 MB |
| How fast does a frozen app wake? | 0.07 seconds after the mouse arrived |
| How much does it use while waiting? | Under 0.2% of one processor core |

**Not tested yet:** ordinary PCs, real power cuts, antivirus, backup tools, and everyday apps such as Office, Discord and games.

## Build it

You need 64-bit Windows 11. The compiler that comes with Windows builds it, so there's nothing to download.

```powershell
powershell -ExecutionPolicy Bypass -File app\build.ps1
```

This makes `app\bin\VHJanitor.exe`. **Opening that file installs it on your PC.** To try it without installing, use the Sandbox below.

### Try it in a throwaway PC

You need Windows 11 Pro with **Windows Sandbox** turned on, and Python 3.12 or later. The Sandbox has no internet access and is deleted when you close it.

```powershell
# The working app on sample files
powershell -ExecutionPolicy Bypass -File tests\run.ps1 -Parts applive
```

```powershell
# One set of tests. The others are listed at the top of run.ps1
powershell -ExecutionPolicy Bypass -File tests\run.ps1 -Parts appfiles -Minutes 15
```

| Folder | What's in it |
|---|---|
| `app/` | The app, and the script that builds it |
| `tests/` | The tests, which only run in Windows Sandbox |
| `tools/` | Trains the 44 KB model that sorts apps by name. Not needed to build the app |
| `docs/` | How it's built, test results, and the pictures on this page |

## Helping

The most useful help is testing on a spare computer: restarts, power cuts, antivirus, backup tools and everyday apps. Say what you did, what happened, and your Windows version. Please leave out file names and personal details.

For a security flaw, follow [SAFETY.md](SAFETY.md) instead of opening a public issue.

## Licence

VH Janitor is free for noncommercial use under the [PolyForm Noncommercial License 1.0.0](LICENSE), with no warranty. In short:

- **Yes:** personal use, and use by charities, schools, public research and health organizations, and government.
- **Yes:** reading, changing and sharing the code for those same purposes, as long as the licence and the notice go with it.
- **Not without separate permission:** using it in a business, or selling it.

The source is open to read, but this isn't an "open source" licence, because it limits commercial use. The licence itself is what counts, not this summary. [Credits](NOTICE).
