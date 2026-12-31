# Changelog

## 7.4.0

### New
- **Free up:** one button in Speed up and on the memory tile of the Overview. It frees memory without closing your open programs: the ones that wait give back what they are not using
- Background programs without a window go into the saving mode of Windows and run normally again when you open them. Small helpers such as Widgets are closed and start again when needed
- The program in use, games, recorders and programs that play sound are left alone
- If you like, it works by itself when three quarters of the memory are full. This is off at first

## 7.3.1

### Changed
- **Mouse test:** a new, realistic mouse. Every button lights up on its own and the wheel turns with yours

## 7.3.0

### New
- **All parts** in Stress tests: loads the CPU, memory, graphics card, video memory and disk one after the other, then all at once, and names the part that looks at fault
- If the PC switches off during this test, Khub tells the next time which part was being tested

### Fixed
- **Temperatures** no longer all stop when one driver does not answer. An old value is not shown as if it were new, and a load test stops when the temperature it depends on is lost
- **Graphics card test:** the desktop and Khub's window go first, so the values keep moving on slower cards
- **Disk temperature** is the same on System information and Disk health, and stays up to date on both

## 7.2.2

### Fixed
- **Duplicates** no longer lists files that belong to programs or software projects, even outside Program Files. A file in a program's own folder is not a spare one, and the program can break when a shortcut takes its place
- If a shortcut was left in place of such a file before, the Shortcuts section of the File finder shows it ticked at the top, and one button turns it back into a real file
- **Temporary files:** the folder of a program that runs from the temporary folder is left alone while it is open
- **Large files:** says so before deleting when a file belongs to a program, game or project

## 7.2.1

### Fixed
- **Drives in USB cases:** Disk health now reads the real name and health of the drive in the case. Before, even a worn drive could show 100% life remaining
- **Total written** was calculated in the wrong unit on some SSDs (a few MB instead of a few TB). Where the unit is not known, nothing is shown instead of a wrong number
- A drive whose health cannot be read says so instead of "Healthy"

## 7.2.0

### New
- **Plain designs:** 21 layouts that draw nothing on your wallpaper and only move the icons. Columns, a bottom row, four corners, a frame, by colour, a circle, a heart, a pyramid, stairs and more

## 7.1.0

### New
- **Design library:** 56 ready designs in the desktop organizer, with large pictures and sorted by kind. Click one to see it on your own desktop, then use it if you like it
- **Designs without boxes:** honeycomb, racing stripes, metro map, posters in huge letters, neon signs, wooden shelves and northern lights. For fun there are Windows 95 windows, command windows and taped notes
- The editor has these looks as well, for panels of your own

### Changed
- The glass designs have their own section and no longer come first

## 7.0.0

### New
- **Desktop editor:** open your desktop in full size and arrange it by hand. Drag icons, draw panels around them, choose their name, colour and look, line icons up in rows, blocks or circles, and undo every step
- **New designs:** glass panels, a game showcase with lit shelves, a side panel, neon frames, colour tiles, a dock and an orbit. Khub draws them into your wallpaper, so nothing has to run in the background
- **Your own designs** are saved and wait in the list
- **Works with Wallpaper Engine:** the panels stand between the moving wallpaper and the icons, and the preview shows your real wallpaper. Khub stays open in the background for this

### Changed
- Undo in the desktop organizer also brings back your own wallpaper

## 6.9.1

### Changed
- **Smooth scrolling:** pages, lists and the menu now glide with the mouse wheel instead of jumping line by line

## 6.9.0

### New
- **Desktop organizer:** looks at your desktop and suggests up to eight layouts, shown with your own icons on your own wallpaper before anything changes. It finds the calm part of the wallpaper, groups programs and games, sorts icons by colour and more. Undo brings the old order back. With several screens you choose which one to arrange, and can gather all icons there
- **Loose files on the desktop** go into folders by kind with one click, also with undo
- **Discord:** the website and our Discord server are two icons at the bottom right

## 6.8.0

### New
- **Windows status** in System info: whether Windows is active, where the activation comes from and until when it is valid
- **Fake server warning:** if a tool has tied Windows to a fake licence server, Khub says so and removes the entry with one click. Useful for used PCs
- **Key on the motherboard:** shows the Windows key the maker stored in the PC, for when you need it after reinstalling

### Changed
- **Release notes** moved from Settings to the bottom of every page, next to "Send a suggestion"

### Fixed
- **White lists:** the lists on the Cleanup page and in the File finder turned white and unreadable while Khub was working

## 6.7.0

### New
- **Shortcuts:** every shortcut left in place of a copy is now listed in the File finder, with the file it opens and whether it still works
- **Repair a shortcut:** a file you moved or renamed is found and its shortcuts are pointed to it again
- **Turn into real files:** one click puts a real copy of the file back where the shortcut is
- **A note next to files:** if you like, a .md file next to the original lists where its shortcuts are. Off by default
- **Release notes:** what changed in every version can now be read in Settings

### Changed
- Khub warns before it deletes a file that shortcuts open. When it deletes copies, it points the shortcuts to the file that stays by itself

## 6.6.0

### New
- **Duplicates by folder:** tick a folder to delete its copies, or to keep it and select its copies everywhere else. Every folder shows how much it would free and where the same files are. Picking files one by one still works
- **Leave a shortcut:** every deleted copy can be replaced by a shortcut that opens the file that stays
- **All drives** can be searched for duplicates at once, and up to 20,000 sets are shown instead of 1,000

### Changed
- Duplicates in Steam's game folders are left alone, because games need their own files
- Khub warns when program files are among the selected copies

## 6.5.1

### Fixed
- **Updates never leave you without Khub:** the new version is first checked to open. If an antivirus blocks it, the version you have stays in place and Khub says so
- **Drivers:** Khub no longer offers packages that Windows always refuses, such as Intel's name-only drivers dated 1968, which ended with "Failed". If Windows keeps the installed driver, Khub says so and does not offer it again, and a real failure now shows its reason
- **Driver scan:** Microsoft stops answering after many searches in a short time, and Khub took that for "up to date". It now waits and goes on by itself, and says so if some devices still got no answer

## 6.5.0

### New
- **VRAM report:** opens the report of MATS, the memory test repair shops use for NVIDIA cards, and shows the errors and bad bits of every memory channel with what the pattern points to. MATS itself is not part of Khub

## 6.4.0

### New
- **Suggestions:** write a suggestion or report a problem from inside Khub, no account needed. Only what you type, the Khub version and your language are sent
- A line at the bottom of every page says that Khub is in beta, with a link to the website

### Changed
- **Bottom of the menu:** Settings and "Check for updates" are now plain, labelled rows, and the line about administrator rights is gone

## 6.3.1

### New
- **Microphone test:** choose which microphone to test

### Changed
- **PC card:** a new, plain design with a ruler that shows where your level stands

### Fixed
- **Fan control:** going back to Automatic could be ignored while Khub was reading the card, so the fan stayed fast. It now always takes effect, is checked and tried again, and a fan left fast by an earlier version is handed back at the next start
- **Open vendor page** no longer opens a web search for makers Khub does not know, because fake driver sites often come first there. It opens the official page of the PC's maker or Microsoft's own driver catalog

## 6.3.0

### New
- **Mouse test:** a realistic mouse whose buttons light up while you hold them and whose wheel turns with yours, a card for every button with its double-click faults, and the polling rate with a live graph, average and stability
- **Keyboard test:** keys sink and light up, every key counts its presses, faulty keys turn red, and there is a European and an American layout
- **Headset test:** left, right and both sides on a drawn headset, a volume slider and the live wave of the microphone

### Changed
- **Overlay in full screen:** it now stays on the game's screen. Khub switches a full screen game to borderless full screen, because Windows shows nothing above the other kind. You can turn this off or choose the other screen

## 6.2.0

### New
- **Overlay in full screen:** when a game takes the screen for itself, the FPS overlay also opens on your other screen. You can also keep it on the other screen all the time

## 6.1.1

### Fixed
- **Sound on several outputs:** it no longer stutters while the PC is busy, starts closer to the original and the delay no longer grows over time

## 6.1.0

### New
- **Themes:** choose between Classic purple, Classic light, Windows dark, Windows light, Amber and Green light in Settings, each with a small preview, or follow Windows

### Changed
- Khub opens in the classic purple look again unless you pick another theme

## 6.0.1

### Fixed
- **Graphs back on the overview:** CPU, memory and graphics card show their last minutes again, with the value under the mouse

## 6.0.0

### New
- **New look:** flat surfaces, one blue and setting rows in the style of Windows 11, in dark and light. The purple gradients, rings and glows are gone
- **New icon:** a cut K that stays sharp in the taskbar
- **Overview with a to-do list:** old drivers, problems, almost full drives and unneeded files, most important first, each with a button to the page that deals with it

## 5.4.1

### Changed
- **Extras in the menu:** the 3D case, PC card, game reports and phone panel are grouped under Extras at the end of the menu, folded until you open them

### Fixed
- **Khub closed while updating drivers:** drivers of the PCI Express slot the graphics card sits in restart the card for a moment, and Khub was reading the card at that moment. Now nothing is read from the graphics card while drivers are installed, those slot drivers go last, and if the card restarts for any other reason (a driver setup, a reset) Khub opens its connection again instead of closing

## 5.4.0

### New
- **Graphics card fan control:** automatic, quiet, balanced, performance or a fixed speed, with the curve drawn and the fan speed now. Every mode reaches full speed by 85 °C and a fixed speed is never below 30%. AMD Radeon RX 5000 and newer keep the curve in the driver; on NVIDIA RTX 30 and newer Khub follows it while it runs. The card gets its own settings back when Khub closes
- **NVIDIA hot spot and video memory temperature:** read from the driver's own sensors, as HWiNFO does. Video memory temperature shows on cards with GDDR6X or newer memory, for example the RTX 3080, 4070 Ti and 4080. Sensors, stress tests, the overlay and the 3D view all use them

## 5.3.0

### New
- **Every device is scanned:** besides Windows Update, Khub looks up each device in the Microsoft Update Catalog, which also has newer drivers Windows does not hand out by itself, for example network, chipset and Management Engine drivers. Packages are downloaded from Microsoft, their signature is checked and Windows' own pnputil installs them only if they fit the device and rank above the current driver
- **New drivers page:** "10 device drivers are outdated" on top, one row per device with its type, current and available date and its own Update button, progress while installing, and the up-to-date ones folded away

## 5.2.1

### Fixed
- **3D view is smooth:** it is now drawn by the graphics card and as one scene, so turning it went from about 12 to over 170 pictures a second here, with a quarter of the processor time. Other pages keep the lighter drawing that uses less memory

## 5.2.0

### New
- **Graphics drivers from the maker:** the Drivers page checks AMD's, NVIDIA's or Intel's own site for the newest graphics driver, compares it with the installed one and downloads the official setup. It only runs if the file is signed by that maker; Intel cards get Intel's own assistant. "Install all in one click" includes it
- **Laptops:** Khub tells a laptop from a desktop by itself, from the case type and a real battery. On a laptop the 3D view shows a laptop, and System info, the problem finder and the 3D view show battery health, charge cycles and capacity. Desktops see none of it
- **Detailed 3D models with RGB:** a liquid cooler with a lit pump and a radiator, lit memory, power stage heatsinks, cables, light strips and fans with light rings; laptops get a rainbow keyboard, a dashboard on the screen and lights along the edges. The colours flow and can be switched off
- **New labels:** new and changed pages show a small "New" label in the menu until you open them

### Better
- Laptops with two graphics choose the gaming card, and NVIDIA cards with unusual names still get the right desktop or laptop driver

## 5.1.0

### New
- **Install all drivers in one click:** Khub searches Windows Update, marks devices that have no driver at all, and installs everything after one question. Devices with no driver on Windows Update are named, so you can get those from the maker
- **Always run as administrator:** on by default and can be switched off in Settings. When Khub starts with Windows it uses a start task, so Windows does not ask every time
- **Video memory faults with a code:** the VRAM test now shows an error code for the bad bits, such as 0xD0, which bits they are and where in video memory the fault was found
- **New UFO test:** three rows at full, half and quarter frame rate over a starry sky, with frame rate, refresh rate, pixels per frame and per second, and a READY bar that turns red when frames are skipped

## 5.0.2

### Fixed
- **Benchmark:** the graphics card test was held at the refresh rate of the screen, for example 180 FPS on a 180 Hz screen. It now runs without that limit, so the score shows what the card can do. Scores are higher than before and not comparable with older results

## 5.0.1

### Fixed
- **Benchmark:** the graphics card part always ended with "cancelled" and no result was saved. A finished run now counts

## 5.0.0

### New
- **Phone panel:** scan a QR code and see FPS, temperatures and load live on your phone. Nothing is installed on the phone; the page is read only, works only on your home network and needs a secret code
- **What caused the stutters:** game reports now say what ran at the moment of each stutter, for example Windows Update using the disk, with the time of the worst ones
- **3D case:** a case you can turn, where the parts take the colour of their temperature and the graphics card fans turn at their real speed. Click a part for its values
- **PC card:** a shareable picture with your parts, benchmark scores and a level from 1 to 99, from Bronze to Diamond. No names or serial numbers on it

## 4.0.0

### New
- **Problem finder:** one click checks memory modules and speed, refresh rate, drive space, disk health, startup programs, drivers, temperatures and more, and says what to do about each problem
- **Crashes explained:** blue screens, sudden shutdowns, driver resets and programs that keep crashing, in plain words with the likely cause
- **Game reports:** Khub notices games and shows average FPS, 1% low, stutters and highest temperatures after you close them, compared with the last time
- **What slows me down:** the overlay and the reports name the limit: graphics card, CPU, memory, video memory, heat or an FPS cap
- **Game mode:** optional. Raises the power plan during a game, restores it afterwards and suggests programs to close
- **Temperature history:** graphs for a day, a week and a month, and a warning when the PC runs hotter than before at the same load
- **Temperature next to the clock:** optional, for the graphics card or the CPU
