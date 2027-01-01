# How VH Janitor is built

One Windows program in C#, built with the compiler that comes with Windows. No outside libraries and no internet code.

## The rule

**Fixed code decides.** Nothing may move, change or delete a file unless every check below passes, whoever or whatever suggested it.

## The parts

| File in `app/` | Job |
|---|---|
| `Program.cs` | Starts the app, the tray icon, installing and uninstalling |
| `Core.cs` | Decides when to work and on what, keeps the history, and controls the worker |
| `Scan.cs` | Looks for files that could shrink and for exact copies. Only reads |
| `Engine.cs` | The only code that changes files |
| `Learn.cs` | Learns when apps are used, and which unfamiliar ones can rest. `Dormant.cs` applies the safety rules to whatever it proposes |
| `sorter.json` | The trained model that sorts apps by name, 44 KB |
| `Dormant.cs` | Freezes, slows and wakes apps |
| `Ui.cs`, `Draw.cs` | The window and its four looks |
| `dormant_apps.json` | Which apps are frozen, slowed or left alone by default |

The app runs a second copy of itself as **the worker**, which scans and shrinks. It has the lowest priority and a hard processor limit. If the app stops, Windows stops the worker too.

## Changing a file

1. Skip it if it is protected: Windows' own files, databases, mailboxes, virtual disks, cloud-only, encrypted, or in use. Also names Windows itself can't open normally, such as ones ending in a dot.
2. Sample it. Skip it if it would save less than 10%.
3. Copy it, with its dates, permissions and attached data.
4. Compress the copy with Windows' own compression (WOF): XPRESS8K normally, or LZX for a file that hasn't been opened or changed for 180 days.
5. Save the copy to disk, read it back, and compare SHA-256 fingerprints and permissions. Attached data is compared by name and size.
6. Write the change to a log.
7. Check that the original hasn't changed and is still the same file, then swap the copy in as one step.

**The stronger setting.** On our samples LZX saved about 11 points more (programs 49.5% to 60.5%, text 64.6% to 75.6%) and took five to six times as long, so it runs after everything else.

- A file already shrunk the fast way is done again, by the same safe steps, once it is old enough. It has to get at least 5% smaller, or the app notes that and doesn't try again.
- Files over 256 MB stay on the fast setting, because shrinking can't be interrupted inside a file.
- If Windows isn't noting when files are opened, programs and games stay on the fast setting, since one used every day would look untouched.
- The estimate after a scan assumes the fast setting, so old files may save more than it says.

**Folders to leave alone.** Chosen in Settings. Nothing in them, or in folders inside them, is shrunk, and no duplicate in them is removed or used as the kept copy. Adding one stops work already under way there. Files already shrunk there stay as they are. A folder is remembered by where it is, so moving or renaming it means adding it again.

Never compress an original in place. In our tests, doing that damaged a file every time the disk vanished partway.

On restart, the disk decides what is still shrunk. The log may be ahead of the disk, never behind it. A file on a drive that is unplugged or locked stays in the log.

## Duplicates

- Off by default. Turning the app on asks about it, with the box unticked. The switch on its card turns it on directly.
- Exact copies of 1 MB or more, in the person's own folders, compared byte by byte. One always stays.
- Never: databases, mailboxes, virtual disks, program parts such as `.dll`, and anything in a project or a folder with "backup" in its name.
- The first time, the person sees the list before anything moves, 400 at a time.
- Extras are compressed and sent to the Recycle Bin. The person's own Windows settings decide when they are deleted. The app never empties the bin. Undo won't write through a folder that has become a link, and never replaces a file.
- A file is left alone if the bin is off or too small for it.

## Freezing and slowing

- **Freezing** uses `NtCreateProcessStateChange`, which Microsoft doesn't officially document. Windows undoes it when the app stops for any reason. The older method, `NtSuspendProcess`, leaves apps frozen after a crash, so don't use it.
- **Slowing** uses Windows' power-saving mode and low priority. The old settings are saved first, because Windows doesn't undo this after a crash.
- Apps freeze after 30 minutes unused. Listed chat and email apps slow down after 2 minutes. They wake when the mouse reaches them, on a click, on a switch of window, or when the app is opened again.
- Never frozen: Windows, services, security, accessibility tools and installers. Left awake: apps playing sound, in a call, moving data, working hard (processor or graphics card) or holding what was just copied, apps whose own launched programs have a window, and browsers another program is controlling.
- Unknown apps are left alone until the person approves them, or they earn it (see Learning).
- A frozen app's memory is marked as spare. Windows takes it back when another app needs it, so free memory may not rise straight away.
- The app asks Windows to tell it about a shutdown before other apps, so frozen ones can wake and save.
- Known problem: programs that ask every window a question, such as some accessibility and automation tools, can wait on a frozen window.

## Learning

`Learn.cs` can rest an unfamiliar app without asking once it has earned it, but only after `Dormant.cs` has applied every safety rule. It can be turned off. A damaged or missing file means starting again from watching.

**When an app will be used.** At the start of each hour, four methods guess which apps will be used: "it was used in the hour before", habit counts, a decision tree, and a neural network with 97 numbers. All are plain C# and learn only on this PC. An hour later each guess is marked. Nothing changes until one method's error is at least 5% lower than the simple rule's. Then an app that is likely to be used waits twice as long before it freezes, or wakes as its hour starts. One that is very unlikely waits half as long.

**Unfamiliar apps.** Each must pass every check and earn each step:

| Step | What happens | To move on |
|---|---|---|
| 1. Watch | Nothing | 7 days, open on at least 5 of them, and nothing that suggests someone relies on it |
| 2. Slow | Slowed when unused, still running | 5 good rests over 3 days, and the sorter is at least 80% sure |
| 3. Short freeze | Frozen for up to 5 minutes at a time | 5 more good rests over 3 days |
| 4. Freeze | Like a listed app | |

- Needing an app within a minute of freezing it costs it a step. After three times it is only ever slowed.
- Pressing **Speed up** or **Wake** on it starts the week of watching again. After two times it is left alone for good.
- An app that works, moves data, starts other programs or uses the microphone while unused is never rested without approval.
- An app that holds a connection to another computer, or accepts connections, is only slowed.
- A program with no window can be slowed after the same week, but never frozen this way. Only programs Windows started by itself count: anything another program started belongs to that program. Names that suggest sound, input devices, networking, cloud storage or protection are left alone.
- An updater is slowed while idle and gets full speed back while it is updating. Updaters from security companies are left alone.

**How soon an app is slowed.** The usual wait is 2 minutes. After a week of watching, an app in front for 2 hours or fewer of the last 8 days waits 30 seconds, and one in front for 20 hours or more waits 10 minutes. Listed chat and email apps follow the same rule.

**The sorter** judges from an app's name, maker and file name whether it only matters while someone is using it. It learned from two lists: 366 apps sorted by a large language model while the app was being built, and 7,471 from the public Windows Package Manager catalogue, sorted by the tags people gave them. `tools/train_sorter.py` turns those into 8,192 small numbers. On makers it had never seen, at the 80% level it called none of the 206 careful apps safe, and recognised 71 of the 160 safe ones. The rest are left to the person.

**Tried and left out: a language model on the PC.** Qwen3.5-0.8B (533 MB on disk, 1.6 GB of memory, 1.2 seconds an app) sorted the same 366 apps. With the cut-off set so about 1% of careful apps slip through, it found 29% of the safe ones. The 44 KB sorter found 70%. Using both together was no better than the sorter alone.

## Staying light

- **Quiet, Normal and Fast** limit the worker to 1%, 5% and 10% of the whole processor. The daily scan keeps to the same limit.
- Checks a person starts by hand may use up to 10%. Undo and Decompress all may use up to half, at the lowest priority, because someone is waiting.
- It works on mains power, once nobody has touched the computer for a minute. When the disk is nearly full it doesn't wait for people to leave.
- Never uses the graphics card.

## Security

- Settings and undo lists can be changed only by administrators once installed, so another program can't use them to make this one move files.
- Links to other folders are never followed.
- A settings folder made by another program is put aside, not trusted.
- Windows parts are loaded only from Windows' own folder, never from the folder the download is in.
- The app deletes only temporary copies it made itself, recognised by a name no person would choose and a list it keeps.

## The window

- Green is on, red is off, amber is paused or needs a look. A word always sits beside the light.
- Orange is shrunk files, blue is duplicates, green is frozen apps, purple is slowed apps.
- Every button says what it does on the bottom line.
- Nothing moves while the window is hidden, or if Windows' animations are off.

## Ideas, not built

- **Predicting which files** a person won't need soon. It must beat the plain "unused for 30 days" rule before it ships.
- **Deep packing** for photos and Office files. It saved about 20% on photos in tests, but needs the app running to open them.
- **A savings forecast**, a clean-up adviser and a similar-photo finder.
