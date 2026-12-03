# bobspoofer

Open `bobspoofer.sln` in Visual Studio to build the Windows Forms app.

Before each **Spoof**, the app saves a dated copy in `%LOCALAPPDATA%\bobspoofer\Backups`.
To roll back, click **Restore** and choose the date and time. The copy applies to the
Windows user, the C: volume and the network adapter it was taken from. The old
single-slot registry backup is retained separately and is not included in this list.

Restart Windows before taking another backup if the C: serial was changed. A
restore can still be selected before restarting.

## Original project notes

# PLUTONIUM SPOOFER TUTORIAL

```css
[Disclaimer]

Use at your own risk! I have tested this tool only on my own system.
I do not know what the effect of modifying the registry key will be be on other systems, under other circumstances.

Works on Windows 10.
```

```css
🔧 How does it work ? 🔧

The software changing your:
MAC ADDRESS, PRODUCTID, HWID, MACHINEID, MACHINENAME

You can check your mac address into the regedit: HKEY_LOCAL_MACHINE\SYSTEM\ControlSet001\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}
You can check your PRODUCTID into the regedit: HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion
You can check your MACHINEID into the regedit: HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography
You can check your MACHINENAME into the regedit: HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\ComputerName\ComputerName
You can check your Volume Serial Number with: cmd.exe "VOL"

```

```css
➕ Software used ➕

VolumeID v2.1
https://docs.microsoft.com/en-us/sysinternals/downloads/volumeid

```

```css
🎮 A spoofer for Plutonium client 🎮

1) Download the exe here: https://github.com/FinishtT/PlutoniumSpoofer/releases/tag/1.0
2) Launch PlutoniumSpoofer.exe
3) Select your specified adaptator card for spoof correctly mac address
4) Click on Spoof button and wait
```
