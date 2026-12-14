# Apps under test (mobile)

App binaries are not committed (git-ignored). Put them here; `Appium__Profiles__<name>__app` in `Config/appsettings.env` points at them.

## Sample shop app (used by `Features/Mobile/MobileLogin.feature`)

| Platform | File | Download |
|---|---|---|
| Android | `Android.SauceLabs.Mobile.Sample.app.2.7.1.apk` | https://github.com/saucelabs/sample-app-mobile/releases/tag/2.7.1 |
| iOS simulator | `iOS.Simulator.SauceLabs.Mobile.Sample.app.2.7.1.zip` | same release page |

```powershell
# from the repository root
Invoke-WebRequest https://github.com/saucelabs/sample-app-mobile/releases/download/2.7.1/Android.SauceLabs.Mobile.Sample.app.2.7.1.apk -OutFile apps/Android.SauceLabs.Mobile.Sample.app.2.7.1.apk
```

## Running the mobile sample (Android)

1. Install Android Studio and create an emulator (Device Manager), or connect a phone with USB debugging on.
   Set `ANDROID_HOME` to the SDK folder and `JAVA_HOME` to a JDK 17+, and check `adb devices` lists the device.
   The SDK needs **platform-tools** and **build-tools** (Appium uses `aapt2` from build-tools to read the APK):
   `sdkmanager "platform-tools" "build-tools;34.0.0"`.
   The emulator needs about 2.5 GB of free memory to start (the 2 GB of RAM the virtual phone gets, plus the emulator itself).
2. The Android driver (UiAutomator2) comes with `npm install`. Check the machine with `npm run appium:doctor:android`.
3. Run (one command: sets `ANDROID_HOME`/`JAVA_HOME`, checks memory, starts the emulator, waits for boot, runs the tests):

```powershell
.\scripts\start-android-emulator.ps1 -RunTests
```

   Other options: no `-RunTests` only starts the emulator; `-Persist` saves `ANDROID_HOME`/`JAVA_HOME` for your user;
   `-Headless` runs it without a window; `-Avd <name>` picks another emulator. A phone already connected over USB is used as is.
   By hand instead:

```powershell
# start the emulator first; the mobile tests run when a device is connected
dotnet test tests/Framework.Tests --filter "Category=mobile"
```

iOS needs a Mac with Xcode: `npm run appium:ios`, then `$env:AF_Appium__MobileProfile='ios'`.

Your own app: add a profile in `Config/appsettings.env` (`Appium__Profiles__<name>__...`), or change `app` of the existing one, e.g.
`Appium__Profiles__android__app=apps/my-app.apk`. Device clouds: set `Appium__ServerUrl` to the cloud hub and
add its capabilities (`sauce:options`-style nested options need a profile per cloud; keep keys in secrets).
