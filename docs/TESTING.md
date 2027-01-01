# Test results and gaps

Every test presses the real app's buttons, or drives its worker, inside **Windows Sandbox**. Nothing here has been proven on an ordinary PC yet.

Run one part at a time: `powershell -ExecutionPolicy Bypass -File tests\run.ps1 -Parts appfiles`

## Results on 1 January 2027

All of these ran on the same build, version 0.4.0. Versions 0.4.1 and 0.4.2 changed only the licence, the publisher name and the version number. Installing, apps, looks, files, scanning and protected folders were checked again on each, and all passed.

| Part | What it checks | Result |
|---|---|---|
| `appfiles` | Shrinking, Pause, forced stops, duplicates, Undo, Decompress all | Passed. Every file identical |
| `appold` | The strongest setting for files unopened for six months | Passed. 8 forced stops partway, no damaged files |
| `appleave` | Folders to leave alone: adding, removing, and work already under way | Passed, 12 checks |
| `appedge` | Unusual names, permissions, attached data, damaged settings | Passed, 52 checks |
| `appmid` | Pause and turning off in the middle of a file | Passed. Paused in 0.7 s |
| `applost` | The disk vanishing partway through work | Passed. 32 interruptions: 11 shrinking, 10 with the strongest setting, 11 returning files to full size. No damaged files |
| `appnew` | One check for each problem found in the December review | Passed, 15 checks |
| `appapps` | Freezing, slowing, waking, a forced stop, install and uninstall | Passed. Woke in 0.07 s when the mouse arrived |
| `apptrust` | An unfamiliar app earning each step, and the ones that must not | Passed |
| `apppace`, `appnight` | Slowing that follows habits, and background programs. `appnight` is the same test with the clock set to late evening | Passed |
| `applearn` | Whether learning beats a simple rule, on 30 made-up people over 70 days | Passed. See below |
| `appscan` | Finding the right files and copies, and an honest estimate | Passed. 18.3 MB estimated, 18.1 MB real |
| `appspeed` | The three processor limits | Passed. See below |
| `applooks` | The four looks, closing and reopening, memory | Passed. 59 MB after the window was opened and closed |
| `applight` | Processor use while waiting | Passed with learning on. 0.14% of one core |

### Guessing which apps will be used in the next hour

| Method | Uses foreseen | Of its "yes" guesses, wrong |
|---|---|---|
| Used in the hour before (the simple rule) | 39% | 49% |
| Habit counts | 55% | 46% |
| Decision tree | 61% | 48% |
| Neural network | 61% | 46% |

The people are made up, so real habits may be easier or harder. For ten made-up people with no pattern at all, learning changed nothing, as intended.

### Speed on a 16-core PC, large text files

| Setting | Used | Speed, PC otherwise idle | Speed in earlier runs |
|---|---|---|---|
| Quiet, 1% | 1.0% | 16 MB a second | 1.4 to 2 |
| Normal, 5% | 4.5% | 116 MB a second | 17 to 21 |
| Fast, 10% | 4.7% | 116 MB a second | 20 to 30 |

The earlier runs handled far less data. Speed depends heavily on what else the PC is doing, because the worker gives way to everything. In the latest run Fast was no quicker than Normal. The limit is a share of the whole processor, so a PC with fewer cores will be slower. The strongest setting takes several times longer.

## Known gaps in these tests

- Pulling the disk never landed on the exact instant of the swap, which is very short.
- `apppace` failed once when it ran just before midnight, before this build. It has passed six times since, including with the clock set to late evening, and the cause wasn't found.
- In two earlier runs, one or two temporary names stayed in the folder list. The one examined had no file behind it, so it looks like the pulled disk's own damage. It didn't happen again, so Windows' repair tool hasn't confirmed that.
- The apps in the trust test are small made-up ones, and a day passes in 12 seconds.
- The 366 apps that measure the sorter were sorted by a language model, not checked by a second person.
- The savings estimate and speeds use made-up text files, not real people's files.

## Not tested yet

- Real restarts, sleep, shutdown and power cuts, and a physical drive.
- Antivirus, backup and search programs.
- Everyday apps: Office, Discord, Steam, games, and real chat apps receiving messages.
- Sound, calls and the camera in this version. Earlier prototypes passed.
- A nearly full disk, and Decompress all with thousands of files, in this version.
- Laptops on battery, PCs with few cores, and hard disks.
- High contrast, screen readers and large text. Tools that question every window can wait on a frozen one.
- Weeks of ordinary use.
