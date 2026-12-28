# Guitar Pro Gamer · UI and UX audit

**Historical review.** This report describes the working copy based on commit `600477c`, including uncommitted changes at the time. Later releases have addressed some findings. Use the [current guide](../README.md) for playing instructions.

**Recommendation.** Start with a ten-minute session in which the player keeps both hands on the guitar. They need to confirm the game can hear them, choose a manageable part, see what to play next, understand a mistake and repeat that transition. The reviewed build made all of this depend on knowing the controls, the musical terms and the app's internal organization at the same time.

## Scope and priorities

The review used the Spanish interface in Godot 4.8 with C# support, a temporary profile, `GPG_TEST=1`, virtual X11, software rendering and dummy audio. Most screenshots used 1280 × 800. The library was also checked at 960 × 640. The exercises came from the bundled songs. Scores, markers and results were simulated.

Visual findings come from screenshots. Code references identify the behavior behind them. The predicted effects on players and the proposed changes still need testing. Open questions include readability at playing distance, actual latency, note detection with noise and real instruments, GPU performance, large libraries and accessibility for left-handed players and people with low vision. The review did not perform deletion tests.

- **P0** covers potential data loss or failure of a core promise.
- **P1** affects playing, learning or trying again.
- **P2** covers clarity, consistency and polish.

## 1. Risks to resolve first

| Priority | Finding in the reviewed build | Acceptance test |
| --- | --- | --- |
| P0 | A converted song could share its folder with other material. The confirmation mentioned the song and its assets, but `DoDelete` traversed all files in the folder. An original composition might have no recoverable source. | Separate hiding a song from deleting it. Show the files affected and offer recovery. In a temporary folder, delete one song and verify that another song, a backup and an unrelated file all survive. |
| P0 | Opening Pause stopped playback. Continue only closed the dialog. Restart cleared the score without seeking or starting playback. | Continue at bar 12 with preparation. Restart at bar 1 or the loop start. Define how closing the menu differs from resuming. |
| P0 | Partial runs could set full-song records. Scores were saved before checking the range. The key included the track but omitted mode, simplification and speed. A single bar at 50% speed could earn three stars. | Preserve practice progress and XP. Show record requirements. Check that loops, seeks and simplified tracks leave the original full-song record intact. |
| P0 | The song card reported a guitar in tune without receiving a signal. It compared the requested tuning to a saved value or the standard default, then hid the tuner shortcut. | Show required tuning, saved tuning and live measurement separately. Always offer the tuner. Disconnect the input and verify the app makes no positive claim. |
| P1 | A click on the scrub area reset grading before the app distinguished a click from a drag. Unjudged events could later count as misses across the whole piece. | An accidental click preserves the score. A deliberate seek explains the switch to practice and limits grading to the selected range. |
| P1 | A six-second summary covered the center as soon as the loop restarted. Four beats at 80 BPM take three seconds. | Repeat a short loop several times and check that every note stays visible. Put the change in accuracy at the edge and details in Pause. |

See [catalog](../src/Songs/SongCatalog.cs), [library](../src/Ui/LibraryView.cs), [editing](../src/Songs/SongEdit.cs), [dialogs](../src/Ui/Dialogs.cs), [grading](../src/Game/GameJudge.cs), [session setup](../src/Ui/AppParts.cs), [game controls](../src/Ui/GameScreen.cs), [playback](../src/Game/SongPlayer.cs) and [feedback](../src/Ui/HudOverlay.cs).

## 2. First launch and returning players · P1

The large, stable menu, familiar icons, strong contrast and angled title gave the stage a clear identity. String navigation let players keep their hands on the guitar. Requiring a separate confirmation to quit prevented accidental strums from closing the app.

On first launch, `RestoreLibrary` loaded Ode to Joy. Continue appeared alongside zero songs and zero plays. Play opened the library, whose song card started in Listen. It was hard to tell when the game would start listening to the player. Convert, Amp, Options and Settings competed with practice. The right side had room while guitar instructions crowded the footer.

On a first visit, offer a one-string input check with visible confirmation and an optional exercise. Keep listening and song selection available without hardware setup. For returning players, display the song, section, speed and last target. Reserve Continue for an actual session. Label the count “Songs played” if that is what it measures. Group tools and settings by task.

An open audio device only establishes a connection. Display the selected device, activity and usable guitar signal separately. Bring the meter, noise gate, latency adjustment and restart closer to the decision to play. After sustained silence, offer to test the input, hear an example or continue without scoring. Explain clipping and uncertain detection before grading. Preserve calibration between sessions.

See [main screen](../src/Ui/Main.cs), [session restoration](../src/Ui/AppParts.cs), [guitar navigation](../src/Ui/Screens.cs) and [settings](../src/Ui/Dialogs.cs).

## 3. Library and preparation · P1

Chord, tuning and note-density filters answer musical questions. Favorites, recent songs, guitar compatibility, track selection, speed and count-in let a player prepare without opening other windows. The song card kept the play action visible.

- Four example songs had three rows of search controls, four management actions and eight columns. Titles were clipped even with an almost empty list. The smaller window made this worse.
- The search field showed advanced syntax before the first query. The card repeated tuning, difficulty and track, reserved empty cover space and needed internal scrolling. Five stars meant difficulty while three meant achievement.
- Estimated difficulty, selected arrangement and simplification settings could disagree. Track selection still showed general statistics. Check this with mixed tunings.
- Ctrl+F opened a second library over the game with two titles, two close controls and management actions. The requested 1210 × 720 window and 1170 × 650 content risked clipping at minimum size.
- “No audio” appeared beside Listen. Explain whether the player will hear a recording, synthesized guide or metronome.

Show a readable title, artist, difficulty in words, duration and progress first. Offer the detailed table for large collections. Show active filters and a way to find the others. Choose a track before describing it. Explain each mode briefly, show active aids and offer a concrete action such as “Learn at 70%”. In-game search should preserve the current position when the player returns.

See [library](../src/Ui/LibraryView.cs), [search](../src/Ui/Screens.cs) and [difficulty options](../src/Ui/Dialogs.cs).

## 4. Reading the fretboard · P1

The physical neck in the foreground connects the display to the instrument. Perspective gives advance notice. Sustains, numbers, hand positions, chord diagrams and sections support different reading strategies. Keep string colors, reversed string order, zoom and the first click that restores hidden controls.

The main challenge is deciding where to look. A chord requires matching a diagram on the left to a name in perspective, a fret number below and a string on the neck. In Learn, the instruction appeared above the target. The player also looks at their hand. Each glance costs time before the next attack.

| Situation | Recommendation |
| --- | --- |
| First note | The headstock helps orientation, but the useful lane is narrow and frets fade on the right. Give a replayable demonstration of string, fret, attack and duration, including open strings. |
| Repeated chords | Frames, open-string lines, names, fingers and arrows stack in depth. Group repeats while preserving beats. Distinguish current and next shapes and highlight the fingers that move. |
| Moving from a note to a chord | Colors identify strings on the neck and fingers in the diagram. Keep the string colors and show fingers with numbers and outlines. |
| Attack feedback | “PERFECT · 8 ms” and several misses occupied the note path for 1.3 seconds at the same anchor. Move text to the side, give a short contact cue and group repeated errors. |
| Streaks | Keep rhythmic feedback clear of upcoming notes. Save large celebrations for rests or the end of a run. |
| Visible controls | Group transport, practice and mixing when paused. During playback keep the target and loop position visible and show input problems when needed. |
| Position shifts | Test wide jumps and rapid changes. Give players a stable reference and advance notice of the next fret. |

Freeze the image just before a chord. Ask what to play, when to enter and what comes next. Repeat at playing distance with controls hidden and without relying on color. Identify which answer is missing before adding another indicator.

See [highway](../src/Ui/Highway3D.cs), [HUD](../src/Ui/HudOverlay.cs), [game screen](../src/Ui/GameScreen.cs) and [widgets](../src/Ui/GameWidgets.cs).

## 5. What each mode teaches and rewards

### Listen · P1

Listening helps players hear the rhythm, prepare their hands and rehearse without scoring. Explain the sound source before playback. The reviewed default looked similar to Challenge, so a beginner could wait for feedback that never came. Keep a discreet Listen indicator and allow practice to start at the current bar.

### Learn · P0 for scoring, P1 for guidance

Keep the unhurried pace and concrete instructions such as “Play string 2 · fret 1”.

- When a note was far from the target or a chord went unrecognized, `CheckWait` could keep waiting without explaining why. After several attempts, distinguish silence, ambiguous input and a different note. Show the detected pitch only when reliable. Offer a reference sound, a position diagram and a skip action.
- The interface offered count-in, metronome and guide settings that waiting mode bypassed, along with backing audio. Adapt the controls to the mode and explain pauses. A reference sound on demand is especially useful here.
- In the reviewed build, ten accepted chords could score 75% and one star. Each accepted chord started at Good, weighted at 0.75. Even ten first-try successes fell short of the 80% and 92% star thresholds and the 90% speed increase. Rejected attempts could disappear from the results.
- Track completions, first attempts and slow transitions separately from timing accuracy. Celebrate completion and suggest one change to repeat.

### Challenge · P1

Keep the distinction between playing early, playing late, missing pitch and sounding extra strings. The streak, multiplier and points give each attempt a consequence.

- A Good hit contributes 75% accuracy and awards 70 points before the multiplier. Explain the weighting in Pause and show successful hits separately from timing quality.
- When a pattern is reliable, “Come in a little earlier” is more actionable than a millisecond offset. If the entire session shows a consistent offset, suggest checking latency compensation.
- The reviewed build discarded a completely silent run at the end. Detect a lost signal earlier while allowing musical rests and distinguishing technical problems from missed notes.

See [input judging](../src/Game/GameJudge.cs), [session scoring](../src/Game/GameSession.cs), [playback](../src/Game/SongPlayer.cs) and [backing audio](../src/Ui/AppParts.cs).

## 6. Pause, loops and results · P1

The timeline, speed controls, section labels, performance map, records and saved progress already point to the passages worth repeating. Use them to guide the next action.

**Pause.** Eleven similar rows put editing and file actions alongside Resume. Give priority to Resume, Repeat section, Restart and Change song, with speed and audio nearby. Move editing to the song card. Allow players to mark loop boundaries without dragging. Show the range, duration, speed and exit action. Validate the order of the endpoints against the track. The reviewed controls accepted values up to 999 and clamped each endpoint separately.

**Results.** “PERFECT! Mastered” appeared from 92% even with misses and red bars. A new record referred to points while nearby text compared accuracy. After a level increase the animation ended at a fixed 5%. The color-dependent map combined different mistakes and required the player to remember bar numbers while opening Options. The most useful learning detail was the smallest line.

Give one verifiable result, one improvement and one action. A simulated result could read as follows.

> **93% accuracy · 3 bars to review**\
> Up 13 percentage points. Start at bar 7.\
> **Practice bars 6–8 at 75%** · Retry song · Back to songs

Let players select a range, hear it and begin with a bar of preparation. Offer a return to the previous tempo or song position when performance improves. Keep XP and celebration secondary. A percentage alone cannot identify the musical cause of a mistake.

See [options](../src/Ui/Dialogs.cs), [loop boundaries](../src/Game/SongPlayer.cs) and [results](../src/Ui/Screens.cs).

## 7. Tools, accessibility and visual design

| Area | Keep | Improve |
| --- | --- | --- |
| Tuner · P1 | Headstock, thick-string reference, steps, muted amp and center zone | Separate the target from live input. Avoid simultaneously reporting success and waiting for a note. Show the adjustment direction and confirm each string. Return to the selected song with its settings intact. |
| Trainer · P1 | Two large diagrams, musical names, tempo and beats | Open a difficult transition with chords and tempo preselected. Explain circles, crosses and finger numbers. Highlight shared fingers and the next movement. |
| Amp · P2 | Presets and live changes | Group the nine sliders by input, tone and volume. Show clipping, support comparison and undo, and separate Save from Delete. |
| Settings · P1 | Meter, devices, language, string order, colors and performance | Group audio, gameplay, display and accessibility. Explain what persists across songs. |
| Import · P2 | Drag and drop, batch conversion and destination selection | Provide one starting point. Explain how missing vgmstream or ffmpeg affects playback. Report each file's outcome and offer to open the result. |
| Editor · P2 | String grid, playback, undo, note selection and audio alignment by ear | Replace the dense shortcut footer with contextual help. Show the save destination, separate copying and overwriting, and make sync edits reversible. |
| Keyboard and guitar · P1 | Arrow keys, strumming and accidental-quit protection | Extend menu navigation to Pause and Results. Restore visible focus after closing dialogs. The reviewed build used non-focusable buttons and Godot reported a focus failure on Retry. Test a complete keyboard session. |
| Language · P2 | Spanish translations, note names and familiar terms | Spell out Metronome, explain a run, distinguish tempo from speed percentage and use BPM consistently. Describe difficulty in words and reserve stars for achievement. |
| Readability · P1 | Cyan contrast, symbols and numbers | Check secondary text, distant frets, checkboxes and legends at playing distance. Offer scaling, high contrast, reduced motion and shape cues. Test both languages, long titles and keyboard focus. |

The menu used bold sports typography, the stage relied on light and depth, and other screens used dense blue panels. Keep the dark musical setting, use cyan for actions and gold for achievements, and reserve string colors for playing. Reduce nested borders, italics and decoration around notes. The editor can support more detail because players use it close up with free hands.

See [theme](../src/Ui/UiSkin.cs), [focus](../src/Ui/Screens.cs), [tools](../src/Ui/ToolDialogs.cs), [converter](../src/Ui/ConverterDialog.cs) and [editor](../src/Ui/SongEditor.cs). Opening the audio dialog from a debug shortcut outside the editor threw an exception in `Fill`. The normal editor route worked. The debug path alone did not establish a failure in normal use.

## 8. Suggested order and validation

1. Protect files and define pause, restart, record eligibility and Learn scoring. Use temporary folders and synthetic sessions.
2. Prototype input, one string, one chord change, a mistake, repetition and a return to the song. Compare two fretboard layouts with the bundled material.
3. Design first launch, resuming, compact and detailed library views, track-specific cards, tuning and hands-free controls.
4. Align shared components, accessibility, settings, import, editing and animation while keeping advanced functions available.

| Scenario | Proposed success criterion |
| --- | --- |
| Beginner with a connected guitar | Recognize the first note in under a minute without outside instructions. Measure hardware setup separately. |
| Wrong or disconnected input | Reach input selection without false confirmation or an unfair grade. |
| Returning player holding a guitar | Resume, pause and retry from Results. Count how often the player releases the guitar. |
| Dense chords at playing distance | Identify the current shape, next shape and change beat. Repeat with reduced motion and hard-to-distinguish colors. |
| Repeated errors in Learn | Explain the target, what the app heard and how to retry or skip. |
| Ten repetitions of one bar | Keep the next entry visible and the song record unchanged. |
| Three weak bars at the end of Challenge | Start the suggested passage in one action and return to the song. |
| Large library in the smallest window | Find track, mode and primary action with long English and Spanish titles. Repeat at 16:9 and increased display scale. |

These are proposed tests for musicians. The main measure is the time between recognizing a mistake and practicing the passage correctly again.
