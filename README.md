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

[Story](#story) · [Gameplay](#gameplay) · [Enemies](#the-things-that-hunt-you) · [Controls](#controls) · [Run the project](#run-the-project) · [Contributors](#contributors)

---

<img src="Assets/Logo%20Ashcombe/Ashcombe%20Hall%20Haunted%20Mansion%20Sticker.png" alt="Ashcombe Hall logo: a haunted manor with a one-eyed ghost" width="460">

</div>

## Story

London, 1893. Eleanor Voss traced a cult called the Pallid Light to an abandoned manor and went in after their book, the Liber Vinculorum. Her last letter ends with a warning: "Follow the rules. Not all of them."

You reach the gates on the last night of October. In the foyer you find the *Rules for the Keeper*, a short list that tells you how to survive the house. Some of those rules will save you. Others were written to hand you over. Eleanor left five notes behind while she worked out which was which, and what you learn from them decides how your night can end. The game has three endings.

<div align="center">
<img src="Assets/_Project/Resources/Endings/Escape.png" alt="A figure in a long coat on the road outside Ashcombe Hall under a red moon" width="760">
</div>

## Gameplay

You explore the manor in first person, solve its puzzles and stay out of sight. Light works against you: standing beside a candle or switching on your flashlight lets enemies spot you from farther away. Sound does too. Crouching is quiet, running carries through doorways and down corridors, and a thrown bottle pulls trouble toward the place where it lands.

The puzzles ask you to break your own cover. One key sits inside a music box that plays loud enough to call the house to you. A door code appears on a mirror once you have lit all the candles in the manor, so you give up your darkness one flame at a time.

You can hide in wardrobes. If you have a microphone, the game listens while you are inside one, and an enemy nearby can hear you talk. The game reads the loudness and does not save the audio.

Pick Normal, Hard or Hardcore before you start. Enemies on the higher settings see and hear farther, and Hardcore removes the checkpoints.

## The things that hunt you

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
