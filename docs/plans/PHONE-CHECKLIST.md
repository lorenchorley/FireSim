# Phone check-list

One list for one installed app: **FireSim 0.9.1** (versionCode 14; it is 0.9.0 with the area choice fixed). It replaces the seven lists in section 12 of `air-slice-wind-detail-honest-speed.md`, which stay there for the details. Nothing here has been tried on a phone yet.

**Only check 12 blocks other work** (decision D42): it must be done before 0.11.0 changes the desktop link. If time is short, do 1, 2, 3, 7 and 12.

## Before you install

**0.9.0 cannot be installed over an older FireSim.** The key that signed 0.8.0 was lost, so Android refuses the update. You must uninstall the old app first, and **that deletes everything it saved**: settings, the last Setup form, stored downloads and area packs. Runs are never saved, so none is lost.

The app can only export text. If you want to keep something, copy it from the Data sets or statistics screens before you uninstall. Later versions will install over 0.9.0, as long as the new signing key is kept.

## The checks

Use Katoomba at 6 km unless a check says otherwise. "Copy the statistics" means: Menu, *Simulation debug statistics*, *Copy*, then paste the text to the agent.

| # | Do this | Look for | What depends on it |
|---|---|---|---|
| 1 | Uninstall the old app, install the APK, switch on airplane mode, start a run in *Auto* | It starts and runs offline. Copy the statistics | The 10-minute limit that chooses *Detailed* or *Fast* (D2), how the phone is named (D5) |
| 2 | Run the speed test (statistics screen), then play 5 minutes at 600x | Does the amber speed button appear, and is its sheet clear? Does the phone get hot? Copy the statistics | When the app says that it is slow; the history size |
| 3 | Orbit to the cliffs with *Picture quality* Low, then High (each needs a new model) | Shimmer, spikes, stretched rock, a long build | How strongly cliffs are sharpened (D19) |
| 4 | Scrub to night; try *Brighter* and *Daylight* | Ground readable, sky still dark, fire still glowing | Night lighting (D13) |
| 5 | With *Homes* on in a town, tap a fire pin, a warning icon, a house, then the ground beside them | The icon opens with its own picture; the ground does not | The tap distances (D25) |
| 6 | Drag with one finger near the horizon, flick, then turn and tilt with two fingers | A wild jump, a glide that goes too far, a turn that feels wrong | Pan limits and turn speed |
| 7 | Outdoors in sunlight, with *Arrows and flow lines* on, zoom from the whole area to about 150 m | Clutter near the horizon, gaps, stutter, lines too thin to see. Do the *Wind detail* words match the picture? | When each wind drawing appears, and its line width |
| 8 | Try the seven *Wind heights* and *Colour the map by speed* | Is *What the fire feels* the right first choice? Is the legend clear? | The default height |
| 9 | Change the wind direction in *Tools*, then *Back to the forecast* | A *Watch out* card, no pause, all changes removed. Copy the statistics | How fast the 3-D air follows a turn |
| 10 | *Air slices*: place a line, *Keep this line*, play at Max for 1 minute, pause, scrub back, *Turn off the slice*. Repeat in landscape | Stutter in the first minute; "recorded air from" with the right time; nothing hidden. Copy the statistics | The recorder's memory and the layout |
| 11 | Pause above a forest, leave the phone untouched for 10 minutes with the screen on | The view stops, no bald patches, one touch wakes it. Note the battery used | The idle stop |
| 12 | **The desktop link**, below | | Everything in 0.11.0 |

### Check 12: the desktop link

The phone and the computer must be on the same Wi-Fi, one that you trust: the link is not encrypted. The computer's firewall must let port 4300 through.

1. On the computer: `npm run build`, then `npm run desktop -- --lan --allow-app`. It prints an address and a code.
2. In the app's Setup, choose *Desktop (another computer)* and type the address with a **wrong code**. Read what it says. Then type the right code and build. The map should say *Running on the desktop*.
3. Choose *Finer*, build Katoomba at 6 km and play. Look for *Finer grid, results differ, not validated*, stutter and heat. Copy the statistics: they hold the delay of the link.
4. While the finer run plays, switch the phone's Wi-Fi off. Note after how many seconds the app says something. Switch Wi-Fi on again after 20 seconds, and note how long the phone's browser needs to open the computer's address again. (The app cannot take up the run again yet: these times are for building that in 0.11.0.)
5. Build and play once more. While it runs, stop the computer's program with Ctrl+C. The app should say *The desktop connection closed.* Tap its button. Either the same run starts again on the phone, or the app says that the phone cannot run that grid and offers the standard detail. **It must never change the grid without saying so.**
6. Close the app and open it again: the address should still be there, and the code should not.

**Optional:** listen to checks 7 and 10 with TalkBack. With *Remove animations* on, the streaks and trees should stand still.

## Results

| # | Date | Phone | Result |
|---|---|---|---|
| | | | none yet |
