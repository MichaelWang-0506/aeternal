# Aeternal: Asset Ownership and Credits Record

Roadmap P1-14. Status as of 2026-12-15. "To confirm" means the repository does
not record where the asset came from: a team member has to fill it in before
commercial distribution. Nothing here is legal advice.

## Team (as shown on the in-game Credits page)

| Name | Role |
|---|---|
| Sedat Unal | Game Implementer |
| Qibo Wang | Game Designer |
| Zack Huang | Art Creator |

## Visual assets

| Asset | Files | Origin | Permission status |
|---|---|---|---|
| Original card art (Steampunk, Thunder) | `Assets/Images/Steampunk/*.png`, `Assets/Images/Thunder/*.png` except the ten below | To confirm (team-created?) | To confirm |
| Ten redrawn card images (Field Repair, Hemorrhage, Pressure Valve, Rivet Shot, Sidestep, Chain Lightning, Eye of the Storm, Overload, Static Charge, Storm Step) | same folders | Drawn by script: `tools/content/gen_card_art.py` (written with Claude Code) | Project-owned output of project code |
| Protagonist, bandits, goblins, Zeus, prologue Thanatos, title city | `Assets/Images/Characters/` | To confirm (team-created?) | To confirm |
| Protagonist animation frames | `protagonist_frames.png` | Derived by script: `tools/content/gen_hero_frames.py` | Follows the source sprite |
| Atlantis cards and characters | `Assets/Images/Atlantis/` | Recoloured by script (`tools/content/gen_atlantis.py`) from the original goblin, bandit, Zeus and card sprites | Follows the source sprites: to confirm with them |
| Hephaestia and Abyss cards | `Assets/Images/Hephaestia/Cards`, Abyss | Recoloured by script (`tools/content/gen_levels34.py`) from the original card sprites | Follows the source sprites: to confirm with them |
| Nine enemy sprites for Hephaestia and the Abyss | `Assets/Images/Hephaestia/Characters`, `Assets/Images/Abyss/Characters` | **AI-generated** on 2026-12-06 with the IMG.LY CoDesign plugin's `asset_generate` (IMG.LY AI gateway), then fitted with `tools/content/fit_sprite.py` | **Check IMG.LY's terms for commercial use of generated images, and which model produced them, before selling** |
| Battle backdrops (Atlantis, Hephaestia, Abyss) | `Assets/Images/Backgrounds/` | Drawn by script: `tools/content/backgrounds.py` | Project-owned output of project code |
| Application icon | `Assets/Branding/AppIcon.png` | Drawn by script: `tools/content/gen_app_icon.py` | Project-owned output of project code |
| UI frames, arena floor, walls, markers, clock dial, effects | none (built at run time) | Code in `Assets/Scripts/FX/` | Project-owned |

## Audio

| Asset | Origin | Permission status |
|---|---|---|
| All music (menu, map, four battle themes, boss, Chronus) | Synthesised at run time by `Assets/Scripts/Audio/ChipSynth.cs` from note data in that file | Project-owned; no samples, no third-party recordings |
| All sound effects | Same | Project-owned |

## Fonts

| Font | License | File kept |
|---|---|---|
| Jersey 10 (The Soft Type Project Authors) | SIL Open Font License 1.1: free for commercial use; the license text must ship with the font; the font cannot be sold by itself | `Assets/Fonts/Jersey10/OFL.txt` |

## Third-party software

| Component | License / terms |
|---|---|
| Unity 6000.2.6f2 and its packages in `Packages/manifest.json` (URP, 2D, Input System, uGUI/TextMesh Pro, Timeline, Test Framework) | Unity Editor terms and the Unity Companion License. Check the plan the team is on (Personal has a revenue cap and splash-screen rules) |

No Asset Store packages, no third-party code libraries and no audio files are
in the repository.

## AI assistance (for a store's disclosure form)

- Nine enemy sprites: AI-generated images (see above).
- Code, generator scripts, procedural art and procedural audio: written with
  Claude Code (Anthropic) under the team's direction.
- Steam asks for AI-generated content to be declared on the content survey;
  itch.io has a "generative AI" tag/disclosure. Fill those in from this table.

## Open before commercial release

- [ ] Fill in every "To confirm" row with the author and the tool used.
- [ ] Written agreement between the three team members on ownership and revenue.
- [ ] Confirm IMG.LY's terms for the nine generated sprites, or replace them.
- [ ] Confirm the Unity plan and its splash-screen requirement.
- [ ] Mention the font and Unity on the Credits page if the platform requires it.
