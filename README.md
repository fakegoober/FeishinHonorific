# Feishin Honorific

shows the song you're playing in [Feishin](https://github.com/jeffvli/feishin) as your
[Honorific](https://github.com/Caraxi/Honorific) title.

![icon](Data/icon.png)

## how to get it

it's built from source. you need the .NET 10 SDK and XIVLauncher with Dalamud.

1. `cd FeishinHonorific` then `dotnet build -c Release`
2. in game, type `/xlsettings`, open **experimental**, and add `FeishinHonorific/bin/Release/FeishinHonorific.dll` under **dev plugin locations**
3. type `/xlplugins`, open **dev tools** and turn **FeishinHonorific** on

## use

- turn on the remote control server in Feishin: settings > window > remote
- type `/feishin` in game and fill in the port and password under "Feishin connection"
- `/feishin on|off|toggle` turns the title on or off

pick one line, a few lines that take turns, or a fixed frame with scrolling text. placeholders are
`{name}` `{artist}` `{album}` `{year}` `{icon}`.

the password is saved in plain text in the plugin's settings, and the connection isn't encrypted.

## licence

AGPL-3.0-or-later. the icon is Feishin's own, from their repo (GPL-3.0).
