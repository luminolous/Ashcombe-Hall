<div align="center">

# Ashcombe Hall: Midnight Adieu

**A first-person stealth horror game where the rulebook wants you caught**

You are Yelena. Eleanor went into Ashcombe Hall three months ago to steal a book, and she never wrote again. Tonight you follow her in, with no weapon and a list of house rules she warned you not to trust.

[![Unity](https://img.shields.io/badge/Unity-6000.3-000000?logo=unity&logoColor=white)](https://unity.com/)
[![C#](https://img.shields.io/badge/C%23-scripts-512BD4)](Assets/_Project/Scripts)
[![URP](https://img.shields.io/badge/URP-17.3-1f6feb)](Packages/manifest.json)
[![Blender](https://img.shields.io/badge/Blender-models-E87D0D?logo=blender&logoColor=white)](BlenderModels)
<!-- Replace https://itch.io/ with the game page once it is live, here and in the line below. -->
[![itch.io](https://img.shields.io/badge/itch.io-coming_soon-FA5C5C?logo=itchdotio&logoColor=white)](https://itch.io/)

**Coming soon to [itch.io](https://itch.io/).** The game is not out yet. We will link the download here on release.

[Story](#story) · [Endings](#endings) · [Gameplay](#gameplay) · [Enemies](#the-things-that-hunt-you) · [Controls](#controls) · [Run the project](#run-the-project) · [Contributors](#contributors)

---

<img src="Assets/Logo%20Ashcombe/Ashcombe%20Hall%20Haunted%20Mansion%20Sticker.png" alt="Ashcombe Hall logo: a haunted manor with a one-eyed ghost" width="460">

</div>

## Story

On 9 July 1893, Eleanor Voss wrote to you from London. She investigated hauntings for the London Society for Psychical Enquiry, and she had traced a cult called the Pallid Light to an empty manor named Ashcombe Hall. The cult had hidden its book there, the Liber Vinculorum. Eleanor planned to go in the next night and take it. If a week passed without another letter, she wanted you to come after her. She signed off with one piece of advice: "Follow the rules. Not all of them."

The second letter never came. Three months later, on the last night of October, you walk through the gates as Yelena, and the front door latches behind you.

In the foyer you find the *Rules for the Keeper*. The Pallid Light wrote them for the Keepers who watch over the house. Some of the rules keep you alive. The cult wrote others to get its Keepers caught, because a caught Keeper becomes one more servant of the house. Eleanor worked this out room by room and left five notes for whoever followed her.

Her notes also tell you what the cult did here in 1871. On another October night, its members bound the servants of Ashcombe Hall to the house. They serve a power they call the Abandoned, and one of his sons keeps a body among the statues. Someone cut out his eyes and sealed a servant's soul inside each one. Those eyes still drift through the rooms, looking for you.

You came for Eleanor and for the book. What you do with the book once you hold it decides how the night ends.

*(This story is not final. We may add or change details before release.)*

## Endings

The game has three endings, and the main menu keeps a gallery of the ones you have reached. **Spoilers ahead.**

**Escape: The Book Kept.** You take the book and walk out through the front door. It holds enough proof to ruin every family in the Pallid Light. That night, at home in London, you wake to slow footsteps in the hall and find the book open on your desk. You do not remember opening it.

**Truth: Unbound.** You find all five notes, learn the order in which the cult bound the servants, and unmake the book on the circle where they made it. The spirits go free and the house starts to fall. You have 90 seconds on Normal to reach the front door. By morning the manor is a ruin, and Eleanor has left you a last page in the ashes.

**Possessed: The New Keeper.** You trust the wrong rule and read the final page aloud. The house goes silent and the eyes turn to you. They have been waiting for a new Keeper, and the next person to open the rulebook will find an eighth rule in your handwriting.

## Gameplay

You explore the manor in first person, solve its puzzles and stay out of sight. Light works against you: standing beside a candle or switching on your flashlight lets enemies spot you from farther away. Sound does too. Crouching is quiet, running carries through doorways and down corridors, and a thrown bottle pulls trouble toward the place where it lands.

The puzzles ask you to break your own cover. One key sits inside a music box that plays loud enough to call the house to you. A door code appears on a mirror once you have lit all the candles in the manor, so you give up your darkness one flame at a time.

<div align="center">
<table>
<tr>
<td width="50%"><img src="Docs/Screenshots/volac-corridor.jpg" alt="A Volac floats in front of a locked door in a dark green corridor"></td>
<td width="50%"><img src="Docs/Screenshots/flashlight-corridor.jpg" alt="Yelena lights a blacked-out corridor full of crates with her flashlight"></td>
</tr>
<tr>
<td width="50%"><img src="Docs/Screenshots/dining-room.jpg" alt="An open drawer with a note inside, in the dining room"></td>
<td width="50%"><img src="Docs/Screenshots/ritual-circle.jpg" alt="The ritual circle with seven sigils and an altar"></td>
</tr>
</table>
</div>

You can hide in wardrobes. If you have a microphone, the game listens while you are inside one, and an enemy nearby can hear you talk. The game reads the loudness and does not save the audio.

Pick Normal, Hard or Hardcore before you start. Enemies on the higher settings see and hear farther, and Hardcore removes the checkpoints.

## The things that hunt you

<div align="center">
<table>
<tr>
<td align="center" width="33%"><img src="Docs/Screenshots/volac.jpg" alt="The Volac, a floating eye with tendrils"><br><b>The Volac</b></td>
<td align="center" width="33%"><img src="Docs/Screenshots/watcher.jpg" alt="The Watcher, a winged stone gargoyle"><br><b>The Watcher</b></td>
<td align="center" width="33%"><img src="Docs/Screenshots/effigy.jpg" alt="The Effigy breaks out of its statue"><br><b>The Effigy</b></td>
</tr>
</table>
</div>

**The Volac** are floating eyes that patrol the rooms. They investigate noises, remember how the house should look, and come over when you leave a drawer open. If one sees you slip away, it searches the wardrobes nearby. Let it reach you and it bursts in your face.

**The Watcher** is a stone gargoyle that sweeps a corridor with its gaze. It cannot move or hear. When it spots you, it screams and the Volac come running.

**The Effigy** starts the night as one statue among several. A timer on your screen counts down to the moment it wakes. It is blind, it hunts by sound, and it kills you in one catch. Later in the night it gets faster.

Under the hood, the hunters share one system. Sight and hearing feed a suspicion meter from 0 to 100, and a state machine uses it to move each enemy between patrolling, investigating, chasing and searching. You can read that code in [`Assets/_Project/Scripts/AI`](Assets/_Project/Scripts/AI).

## Controls

| Key | Action |
|---|---|
| `W` `A` `S` `D` / Mouse | Move / look |
| `Shift` / `C` or `Ctrl` / `Space` | Run / crouch / jump |
| `E` | Interact, hide, pick up |
| `1` `2` `3` | Hold the key, flashlight or bottle |
| `F` | Flashlight |
| Left click / `Q` | Throw / drop |
| `R` / `Tab` / `Esc` | Inventory / journal / pause |

## Run the project

You need Unity **6000.3.23f1**. Clone the repository, add the folder in Unity Hub, and let Unity import the assets the first time you open it.

```bash
git clone https://github.com/luminolous/Ashcombe-Hall.git
```

Open `Assets/_Project/Scenes/MainMenu.unity` and press Play to start from the menu. The manor itself is in `Assets/_3DStealthGame/Scenes/Ashcombe.unity`. To make a Windows build, choose **Ashcombe > Build Windows (.exe)** in the Unity menu bar, then look in the `Builds` folder.

Our code, scenes and tests are in `Assets/_Project`. The `.blend` sources for the creatures and props are in [`BlenderModels`](BlenderModels). To run the tests, open **Window > General > Test Runner** and pick PlayMode.

## Contributors

<div align="center">
<table>
<tr>
<td align="center" width="180">
<a href="https://github.com/luminolous"><img src="https://github.com/luminolous.png?size=200" width="100" alt="luminolous"><br><b>luminolous</b></a>
</td>
<td align="center" width="180">
<a href="https://github.com/belvanykennetta"><img src="https://github.com/belvanykennetta.png?size=200" width="100" alt="belvanykennetta"><br><b>belvanykennetta</b></a>
</td>
<td align="center" width="180">
<a href="https://github.com/Eatherrr"><img src="https://github.com/Eatherrr.png?size=200" width="100" alt="Eatherrr"><br><b>Eatherrr</b></a>
</td>
</tr>
</table>
</div>

## License and credits

We release our own code under the [Apache License 2.0](LICENSE). That license does not cover the third-party assets in this repository, which stay under their original authors' terms. They include Unity's 3D stealth game tutorial, the Bloodlines UI kit and the MonsterMutant 7 character pack.
