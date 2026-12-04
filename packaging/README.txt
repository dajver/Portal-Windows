Portal - mirror an Android or iOS screen on Windows
===================================================

HOW TO RUN
----------
1. Unzip this whole folder somewhere (Desktop is fine).
   Keep all the files together - Portal.exe will not work on its own.
2. Run Portal.exe.

Windows will probably show a blue box: "Windows protected your PC".
This is because the app is not code-signed, NOT because anything is wrong
with it. Click "More info" -> "Run anyway".

If Windows Explorer refuses to extract, right-click the .zip ->
Properties -> tick "Unblock" -> OK, then extract again.


WHAT YOU NEED
-------------
- Windows 10/11, 64-bit. (No .NET install needed - it is bundled.)
- A REAL Android phone or tablet, connected by USB cable.
  Emulators do not work; they fail with a virtual-encoder error.
- USB debugging turned on:
    Settings -> About phone -> tap "Build number" 7 times
    Settings -> Developer options -> enable "USB debugging"


FIRST RUN - IMPORTANT
---------------------
When you plug the device in, LOOK AT THE DEVICE SCREEN. It will show a
prompt: "Allow USB debugging?" - tap ALLOW.

Until you tap Allow, Portal shows no devices at all and just says
"Connect a device with USB debugging on, then Refresh." That is the most
common reason it looks broken. Tap Allow, then press Refresh in Portal.


USING IT
--------
- Pick your device from the dropdown, press Cast.
- A mirror window opens. You can click and type into it to control the
  device.
- Options: keep device awake, turn the device screen off while casting,
  open fullscreen.
- Press Stop, or just close the mirror window.


IPHONE / IPAD
-------------
Portal is ready for iPhones/iPads as soon as it opens. The first time,
Windows asks for admin permission to allow Portal through the firewall -
click Yes.

Over Wi-Fi: the PC and the device must be on the SAME Wi-Fi network
(Personal Hotspot OFF on the device).

Over USB (one-time setup):
  - Install "Apple Mobile Device Support" (winget install
    Apple.AppleMobileDeviceSupport) or iTunes - Apple's USB driver.
  - Plug the device in, tap "Trust", turn on Settings -> Personal Hotspot.
    (Your carrier plan must allow hotspot.) Portal shows "Ready over USB".

Then on the iPhone/iPad: Control Center -> Screen Mirroring -> "Portal".
The mirror window opens. It is VIEW ONLY. To finish, stop mirroring on the
device.

If "Portal" does not show up on the device:
- Make sure Portal is open and the status says "Ready".
- Guest Wi-Fi / "client isolation" on the router blocks it.
- Over USB: re-toggle Personal Hotspot and re-plug the cable.

If the app says iOS mirroring needs UxPlay, this copy was packaged
without the tools\uxplay folder and can only mirror Android.


WHAT'S INSIDE
-------------
tools\  - scrcpy (https://github.com/Genymobile/scrcpy, Apache 2.0) and
          adb from the Android SDK platform-tools. Portal is a front end
          that drives these; see tools\LICENSE.txt.
tools\uxplay\ - UxPlay (https://github.com/FDH2/UxPlay, GPL-3.0), the
          AirPlay receiver used for iPhone/iPad, with the GStreamer
          runtime it needs. See tools\uxplay\NOTICE.txt.
