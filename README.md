<h1 align = "center">Ciallo ～(∠・ω< )⌒★!</h1>
<h3 align="center">The next-generation vector paint program in your dreams.</h3>
</br>
<div align="center">

[![Steam](https://img.shields.io/badge/steam-%23000000.svg?style=for-the-badge&logo=steam&logoColor=white)](https://store.steampowered.com/app/3973810)
[![Discord](https://img.shields.io/discord/1115272560196726834?style=for-the-badge&logo=discord)](https://discord.gg/2tFk8f2Vqm)
[![Pixiv](https://img.shields.io/badge/pixiv-0096FA.svg?style=for-the-badge&logo=pixiv&logoColor=white)](https://www.pixiv.net/artworks/137703808)
[![Patreon](https://img.shields.io/badge/Patreon-F96854?style=for-the-badge&logo=patreon&logoColor=white)](https://www.patreon.com/cw/ShenCiao)


[![License](https://img.shields.io/github/license/ShenCiao/Ciallo.svg)](https://github.com/ShenCiao/Ciallo/blob/main/LICENSE)
[![Ask DeepWiki](https://deepwiki.com/badge.svg)](https://deepwiki.com/ShenCiao/Ciallo)
[![GitHub Release](https://img.shields.io/github/v/release/ShenCiao/Ciallo)](https://github.com/ShenCiao/Ciallo/releases)

</div>

---

Ciallo is a vector graphics program for digital painting (illustration and animation).
It supercharges the vector features in paint software like Toon Boom Harmony, CSP, and Krita;
and produces real-time renderable vector images for web, 2D games or anywhere else having GPU access.

[![](/.github/ScreenShot.png)](https://shenciao.github.io/brush-rendering-tutorial/gallary/inaba-meguru/)

The above screenshot shows an illustration drawn (traced) by the developer. You can click the image or this [link](https://shenciao.github.io/brush-rendering-tutorial/gallary/inaba-meguru/) to inspect it in vector format within your web browser, and read the detail description and GPU rendering performance.

## Download (Free on all platforms)

[![Steam](https://img.shields.io/badge/steam-%23000000.svg?style=for-the-badge&logo=steam&logoColor=white)](https://store.steampowered.com/app/3973810)
[![GitHub Release](https://img.shields.io/github/v/release/ShenCiao/Ciallo)](https://github.com/ShenCiao/Ciallo/releases)

Recommended [STEAM](https://store.steampowered.com/app/3973810) for the best version control.

### System requirements

| Requirement | Windows | macOS | Linux |
| --- | --- | --- | --- |
| System | Windows 10 or later (x64) | Mac with any Apple M-series chip | Linux (x86-64) |
| Minimum memory | 4 GB | | 4 GB |
| Minimum GPU | NVIDIA GeForce GTX 1650 or AMD Radeon RX 6500 XT | Built-in Apple GPU | NVIDIA GeForce GTX 1650 or AMD Radeon RX 6500 XT |

- Monitor: A refresh rate greater than 100 Hz is highly recommended for the best drawing experience
- Tablet: Use your tablet at its maximum polling/reporting rate.

Recommend closing any other software that heavily uses your GPU before opening Ciallo.

## Development guideline

**Digital painting first**

Although Ciallo focuses on vector features, it is NOT intended to replace those for graphic design software like Inkscape, Illustrator or Figma.
Instead, it aims to support digital painting like CSP or Krita. See the [FAQ](#digital-painting-vs-graphics-design) if you are confused.

**Game art first**

Except for the core illustration and animation, Ciallo prioritizes features supporting video game development in vector graphics.
Ciallo is becoming a DCC program providing vector hand-drawn assets, including 2D illustrations, animations and hand-drawn textures for 3D.

## Support Ciallo's R&D

Ciallo's mission is to bring advanced hand-drawn art techniques from dream to life, make something impossible possible.
It needs your support to keep them free and accessible to everyone.

[![Become a Patron!](https://c5.patreon.com/external/logo/become_a_patron_button.png)](https://www.patreon.com/cw/ShenCiao)


## Credits

### Project name

The name "Ciallo" is a combination of the Italian "Ciao" and English "Hello", and means "Hello". It comes from the galgames developed by [Yuzusoft](https://www.yuzu-soft.com/). We won't shame this name.

### Coding frameworks/libraries

- [Avalonia](https://avaloniaui.net/): GUI framework.
- [Frent](https://github.com/itsBuggingMe/Frent): Unity-like (gameobject/entity) component pattern.
- [CGAL](https://www.cgal.org/): Complex geometry operations.
- [R3](https://github.com/Cysharp/R3): Signal on steroids and reactive programming.
- [DuckDB.NET.Bindings.Full](https://www.nuget.org/packages/DuckDB.NET.Bindings.Full): `.ciallo` project file persistence.
- [MessagePack](https://github.com/MessagePack-CSharp/MessagePack-CSharp): Binary serialization.
- [System.Text.Json](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/): Source-generated JSON serialization.
- [Stateless](https://github.com/dotnet-state-machine/stateless): Managing complex interactive states (tool system).
- ~~Godot~~: Removed since v0.0.5.

### Citation

Check Ciallo's [research project] if you are interested in how Ciallo's unique features are implemented.

SIGGRAPH 2024 Technical Paper (Conference Track)

    @inproceedings{10.1145/3641519.3657418,
       author = {Ciao, Shen and Guan, Zhongyue and Liu, Qianxi and Wei, Li-Yi and Wang, Zeyu},
       title = {Ciallo: GPU-Accelerated Rendering of Vector Brush Strokes},
       year = {2024},
       isbn = {9798400705250},
       publisher = {Association for Computing Machinery},
       address = {New York, NY, USA},
       url = {https://doi.org/10.1145/3641519.3657418},
       doi = {10.1145/3641519.3657418},
       booktitle = {ACM SIGGRAPH 2024 Conference Papers},
       articleno = {3},
       numpages = {11},
       keywords = {brush stroke rendering, digital painting, vector graphics},
       location = {Denver, CO, USA},
       series = {SIGGRAPH '24}
    }

SIGGRAPH 2023 Talk

    @inproceedings{Ciallo,
       author = {Ciao, Shen and Wei, Li-Yi},
       title = {Ciallo: The next-Generation Vector Paint Program},
       year = {2023},
       isbn = {9798400701436},
       publisher = {Association for Computing Machinery},
       address = {New York, NY, USA},
       url = {https://doi.org/10.1145/3587421.3595418},
       doi = {10.1145/3587421.3595418},
       booktitle = {ACM SIGGRAPH 2023 Talks},
       articleno = {67},
       numpages = {2},
       keywords = {Digital painting, stylized stroke, arrangement, vector graphics. coloring, graphics processing unit (GPU)},
       location = {Los Angeles, CA, USA},
       series = {SIGGRAPH '23}
    }

## Build Guide

See the [Contributing Guide](.github/CONTRIBUTING.md#how-to-build) to build the Avalonia desktop app.

## Tech FAQ

Shen answers the following questions:

### Digital painting vs. Graphics design?
Ciallo is designed for digital painting--producing hand-drawn illustrations and animations, rather than graphic design tasks such as logos, web layouts, or UI/UX assets.

You may wonder about the difference: think of it like game development compared with front-end web development. Both involve creating visual elements, but they require different technical skills and tools, and two seperate groups of artists and developers working on them.

With unlimited resources Ciallo could support both, like the Affinity 3 does, but most programs focus on one area for a better user experience:
Krita, Clip Studio Paint, and Procreate emphasize hand-drawn art, while Adobe Illustrator, Figma, and Inkscape specialize in graphic design.

But Ciallo's stroke-rendering technology is not limited to digital painting. Everywhere needs stylized lines/strokes could use it. Feel free to ask me for support if you'd like to use Ciallo's brushes while developing graphic-design or other software.

<details>

<summary>Lagacy FAQs</summary>

## (Ciallo was developed on the Godot game engine but removed godot since v0.0.5)

### Why develop on a game engine?

**TL;DR**: I cannot handle the complexity of Vulkan.

My first attempt to develop Ciallo was with raw Vulkan, [project link](https://github.com/ShenCiao/CialloVulkan), motivated by the rather naive reason: “my next-generation technology should be built on next-generation technical foundations.”

I soon realize the complexity of Vulkan: it isn’t designed for one-person projects, and even highly experienced graphics engineers can make simple yet catastrophic mistakes, see [Cherno’s Vulkan story](https://youtu.be/bUUZ1iD9_e4?si=vVCUxXU-dScgcZx5&t=1438). Only large teams can truly afford the mental burden of Vulkan.

So, I decided to sacrifice the freedom of controlling graphics in exchange for productivity. Under this idea, one of the game engines is the best choice.

You can consider Ciallo as a building/RTS game, e.g., _City Skylines_, _Warcraft III_. Players build strokes (polylines) and place color blocks (polygons) in the game world (canvas).

### Why Godot, not Unity or Unreal?

Godot has the best 2D rendering infrastructure and GUI widgets.

For example, as of June 2025, Godot is the only engine that supports rendering a filled polygon directly from a list of points (without manual tessellation).
Moreover, Godot’s `ColorPicker` control convinced me to choose it over Unity.

On the other side, Godot's convenience brings potential limitations on rendering.
I'm far away from being familiar with the low-level [`RenderingDevice`](https://docs.godotengine.org/en/stable/classes/class_renderingdevice.html#class-renderingdevice) api of Godot.
If we have to give up using Godot for whatever reason someday, we may consider using [defold](https://defold.com/) or [flax](https://flaxengine.com/).

### Why not GDScript?

Dynamically-typed languages cannot support our project (or, IMHO, any projects that need more than 5 custom types). C# is a better choice, also for its larger community.
Developing a mature programming language is as hard as developing the game engine itself.
GDscript is doubling the efforts as Godot grows.

</details>

### Why remove Godot?

Ciallo used to develop on the Godot game engine, but removed it since v0.0.5.

Godot community is full of anti-AI fanatics.
If you are use AI coding a single line or even a single character of code, I recommand do not show your project to Godot community or your post will be downvoted by hundreds then banned by official maintainers. Hunters there find AI usage with magnifier.

Ciallo severs for 2D game development. It's wise to stay away from a community enthusiastic on witch hunting.

After migrating to Avalonia, Ciallo is now fully coded by AI agents.
I make no apologies for coding with AI.
Its software architecture and UI/UX were designed by me, and all the unique creations and designs in this software are attributed to me with pride and honor rather than to AI.

If you aganist ai coding in software like this, Adobe's yearly subscription with cancellation fee is the best fit for you.

[Contributing Tab]:https://github.com/ShenCiao/Ciallo?tab=contributing-ov-file

[research project]:https://github.com/ShenCiao/CialloResearch

[Shen Ciao]:https://github.com/ShenCiao
