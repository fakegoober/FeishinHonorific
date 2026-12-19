# Feishin Honorific

shows the song you're playing in [Feishin](https://github.com/jeffvli/feishin) as your
[Honorific](https://github.com/Caraxi/Honorific) title.

![icon](Data/icon.png)

## how to install

1. in game, type `/xlsettings` in chat
2. open the **experimental** tab
3. under **custom plugin repositories**, paste this link:

```
https://raw.githubusercontent.com/fakegoober/dalamud-plugins/main/repo.json
```

4. click the **+** button, then the save button
5. type `/xlplugins`, search for **Feishin Honorific** and click **install**

## use

- turn on the remote control server in Feishin: settings > window > remote
- type `/feishin` in game and fill in the port and password under "Feishin connection"
- `/feishin on|off|toggle` turns the title on or off

pick one line, a few lines that take turns, or a fixed frame with scrolling text. placeholders are
`{name}` `{artist}` `{album}` `{year}` `{icon}`.

the password is saved in plain text in the plugin's settings, and the connection isn't encrypted.

## licence

AGPL-3.0-or-later. the icon is Feishin's own, from their repo (GPL-3.0).
