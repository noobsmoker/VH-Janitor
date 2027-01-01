# Safety

**This is an early test version. Keep a separate backup of anything you care about.**

## What could go wrong

| Risk | What the app does about it | What is still unproven |
|---|---|---|
| A file is damaged | Works on a copy, checks it, then swaps it in one step | Real power cuts, and drives that report a save before it is finished |
| The disk fills up | Leaves files alone when there is no room for a copy, and checks each drive before Decompress all | A drive that fills up during the work on an ordinary PC |
| A "duplicate" was a deliberate backup, or another program needs it | Off by default, compares every byte, always keeps one, and shows the list the first time. Looks only in your own folders, and skips backup folders, projects, databases and program parts. Uses the Recycle Bin | It can't know why you kept a copy |
| A frozen app loses a connection or misses a message | Freezes only listed apps, apps you approve, and unfamiliar ones that earned it, and leaves calls, sound and busy apps alone | Most real apps, including Office, Discord and games |
| It freezes an unfamiliar app that was doing something important | Watches it for a week, starts with slowing, tries short freezes first, and never freezes one that holds a network connection or whose name suggests someone relies on it. Learning can be turned off | It judges names, and names can mislead. Only made-up apps have been tested |
| Unsaved work in a frozen app | Freezing keeps it in memory. Apps wake if ours stops, and it asks Windows to tell it first when the PC shuts down | It is still lost if the PC restarts or loses power, as with any open app |
| Antivirus or backup tools react badly | Uses Windows' own compression | Not tested |

## Things to know

- **Administrator rights.** The app runs with administrator rights. A security flaw in it would be serious, and no independent security review has been done. Sign in with an administrator account to use it.
- **An undocumented Windows function.** Freezing relies on one. A Windows update could change it.
- **Shrunk files on other systems.** Files shrunk this way open normally in Windows 10 and 11. Other systems reading the drive directly, such as Linux, may need extra support.
- **Its own records.** Settings, history and the log of shrunk files stay on your PC. They are kept in `C:\ProgramData\VHJanitor`. They contain file names, and which apps you use at which times. Uninstalling leaves them there, so the log of shrunk files isn't lost. You can delete the folder yourself.
- **One person per PC.** It hasn't been tested with several people using it on the same PC.
- **No automatic updates.** Look at the releases page for fixes.

## If something goes wrong

1. Turn the app off. Frozen apps wake straight away.
2. Shrunk files need nothing special: they open without the app. **Decompress all** returns them to full size and turns the app off.
3. For a removed duplicate, use **Undo**, or restore it from the Recycle Bin if Windows hasn't deleted it.
4. If the app stops working, look for `problems.txt` in `C:\ProgramData\VHJanitor`. It can contain file names, so read it before sharing it.

## Reporting a problem

Say what you did, what happened, and your Windows version. Leave out file names and personal details. If you find a security flaw, please report it privately using GitHub's **Report a vulnerability** button instead of a public issue.
