# PortalKeepers

**Unity 6 · C# · Input System**

A 3D puzzle prototype about switching characters, interacting with objects and opening paths through a level. I use it to practice gameplay programming and to explore how an editor can support learning.

## Follow an interaction

1. [PlayerInteraction](Assets/Scripts/Player/PlayerInteraction.cs) casts a ray forward and checks whether the object implements [IInteractable](Assets/Scripts/Interaction/IInteractable.cs).
2. The player sees a prompt when a valid target is within reach. [InteractionSwitch](Assets/Scripts/Interaction/InteractionSwitch.cs) shows how a target handles an interaction.
3. Compare the switch with [PressurePlate](Assets/Scripts/Interaction/PressurePlate.cs) and [PuzzleDoor](Assets/Scripts/Interaction/PuzzleDoor.cs) to explore the puzzle mechanics.

Other systems include [character switching](Assets/Scripts/Player/CharacterSwitcher.cs), [companion movement](Assets/Scripts/Player/CompanionFollow.cs) and a [crystal counter](Assets/Scripts/UI/CrystalHUD.cs).

## Open the prototype

Open the repository root in Unity Hub with Unity 6000.3.28f1. Once packages finish importing, open [SampleScene](Assets/Scenes/SampleScene.unity) and enter Play Mode.

This project includes an earlier embedded version of the teaching tools. For the standalone extension, see [Unity Tutor](https://github.com/XeyloX/UnityTutor). Avoid installing both copies in this project.
