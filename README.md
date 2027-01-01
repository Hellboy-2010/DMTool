# DMTool

DMTool is a Windows application for game masters who use a TV or monitor as a tabletop battle map. You see and edit the table in the main window; the players see the result on the table screen.

![DMTool main window](main_window.png)

## Features

- **Live view of the table**: whatever you reveal, move or hide in the main window happens on the table screen as well
- **Live or prepare**: show changes immediately, or collect them and send them to the table in one go
- **Fog of war**: brush, rectangle and polygon, each for revealing and covering, with undo. The fog is solid for the players and adjustable for you
- **Maps**: images, videos and Universal VTT files (`.dd2vtt`, `.uvtt`, `.df2vtt`), for example exported from Dungeon Alchemist
- **Rooms and doors**: with Universal VTT maps, one click reveals a whole room; open doors connect rooms
- **True scale**: with the screen diagonal entered in the settings, Universal VTT maps open with one grid square equal to one inch. Larger maps show a section that you move and resize with the map tool (K). For plain images, measure the grid once (G): drag a rectangle over a few squares and DMTool aligns itself to the lines
- **Images** such as tokens and handouts: move, scale and rotate them in the view, and use the eye icon to decide what the players see. Images lie on top of the fog
- **Full screen** (F11): only the table, toolbars appear when the mouse touches the edge of the screen
- **Black out** the table screen at any time (F8)
- The table is saved automatically and restored on the next start
- Images from anywhere: drag them from a folder or a browser, paste them from the clipboard, or use "Sende an DM-Tool" in the Explorer context menu while DMTool is running

The user interface and the built-in help (F1) are in German.

## System Requirements

- Windows 10 or 11, 64 bit
- A second screen, with Windows set to "Extend" (Win+P)

## Installation

1. Download the latest release from the [Releases](https://github.com/Hellboy-2010/DMTool/releases) page
2. Run `DMTool.exe`. No installation and no separate .NET runtime required

## Usage

1. Connect the table screen. DMTool picks the largest additional screen; choose another one in the settings
2. Open a map, or drag a file onto the window. New maps start fully covered
3. Reveal with the left mouse button; the right button does the opposite
4. Add images. They start hidden until you click the eye

Without a map the table screen stays transparent, so a map shown by another program remains visible under fog and images.

### Sending images from Chrome or Edge

Settings > "Einrichten" places a small browser extension in a folder and explains how to load it. It adds "Sende an DM-Tool" to the context menu of images while DMTool is running. The extension talks only to DMTool on the same computer, and DMTool accepts requests from this extension only.

### Shortcuts

| Key | Action |
|---|---|
| F1 | Help |
| F7 | Show exactly what the players see |
| F8 | Black out the table |
| F11 / Tab | Full screen / show toolbars in full screen |
| Ctrl+Enter | Send prepared changes to the table |
| Ctrl+V / Ctrl+Shift+V | Paste as image / as map |
| Ctrl+Alt+V | Paste as image while another program is active |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| V, K, G, B, R, P, Z | Select, map section, measure grid, brush, rectangle, polygon, room |
| Ctrl+Plus / Ctrl+Minus | Resize the map (map tool), otherwise zoom your own view |
| X | Switch between revealing and covering |
| Mouse wheel | Brush size, map scale or image size, depending on the tool |
| Ctrl+wheel, middle button | Zoom and pan your own view |

## Building from Source

### Prerequisites
- Visual Studio 2026 or later
- .NET 10 SDK

### Steps
1. Clone the repository
2. Open DMTool.sln in Visual Studio
3. Build the solution using Build > Build Solution
4. Run the application using Debug > Start Debugging

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

## Acknowledgments

- Created by Robert Bladowski with the help of an AI (Claude Opus by Anthropic)
- Built using WPF (Windows Presentation Foundation)

## Contributing

Contributions are welcome! Please feel free to submit a Pull Request.

1. Fork the repository
2. Create your feature branch (`git checkout -b feature/amazing-feature`)
3. Commit your changes (`git commit -m 'Add some amazing feature'`)
4. Push to the branch (`git push origin feature/amazing-feature`)
5. Open a Pull Request
