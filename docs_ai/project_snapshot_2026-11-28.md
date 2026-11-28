# Orion Windows — Project Snapshot

Captured: 2026-11-28
Repository: dragon26-26/orion-windows
Source forked from: kagisearch/orion-windows
Working branch: custom-build
Default branch preserved: main
License: Apache-2.0
Version file: 0.4.1-ms.4.rc.2

## Purpose

This file records the current technical state of the Orion Windows fork so future work can continue without rediscovering the repository structure, architecture, build setup, known limitations, and documentation map.

## Project overview

Orion for Windows is a dual-engine web browser for Windows. It supports:
- WebKit
- CEF / Chromium / Blink

The browser engine is selected at runtime, not at build time. One process uses exactly one engine. A change of engine takes effect after relaunch.

The project combines:
- C# / WinUI 3 frontend
- C++ engine-independent backend facade
- WebKit engine plugin
- CEF/Blink engine plugin
- Shared cross-platform core from Orion Linux

## Primary architecture

Frontend:
- Orion/
- C#
- WinUI 3
- MVVM
- CommunityToolkit.Mvvm

Backend:
- OrionBackend/
- C++
- OrionBackend.dll is the engine-free facade
- P/Invoke is the boundary between C# and the native backend

Engine plugins:
- OrionEngineWK.dll for WebKit
- OrionEngineB.dll for CEF/Blink

Shared core:
- external/orion-gtk
- linked statically into the facade
- shared with Orion Linux
- owns databases, settings, profiles, history, bookmarks, passwords, reading list, sync-related structures, and WebExtensions runtime

## Engine selection

Startup engine selection:
- command line: --engine=webkit or --engine=blink
- otherwise the profile setting browser_engine
- default: webkit

Exactly one engine is loaded per process.

## Process model

- One browser process per profile on Windows
- Profile process owns that profile's database
- Single-instance behavior is coordinated with a profile mutex
- Other launches communicate using a named pipe
- Core uses libuv
- WinUI owns the UI thread
- Core event loop is integrated with the UI thread

## Main repository directories

- Orion/ — C# WinUI 3 browser UI
- OrionBackend/ — C++ facade and both engine plugins
- OrionPackage/ — MSIX packaging
- OrionCodeGen/ — C++ code generator for C++/C# wire structs
- OrionCoreGen/ — vcpkg install + core regeneration orchestration
- OrionCefSetup/ — CEF provisioning
- UnitTest/ — xUnit v3 tests
- ci/ — canonical build/test scripts
- scripts/ — build helpers
- ports/ — vcpkg overlay ports
- external/ — submodules, including Orion Linux core and vcpkg
- vendor/ — CEF distribution/source/version pins
- docs/ — manually maintained documentation
- docs_ai/ — AI-maintained technical documentation
- icons/ — app icons
- publish/, crash_dumps/, x64/, bin/ — build/runtime output

## Submodules

external/orion-gtk:
https://github.com/kagisearch/orion-linux

external/vcpkg:
https://github.com/microsoft/vcpkg

## Major root files

- README.md — human setup and feature status
- CLAUDE.md — detailed architecture/build/code guidance
- Orion.slnx — Visual Studio solution
- Directory.Build.props
- Directory.Build.targets
- MSVC_VERSION
- VERSION
- vcpkg.json
- vcpkg-configuration.json
- vcpkg-tools.json
- .vsconfig
- .gitmodules
- cef.py.cmd
- vcpkg.cmd
- vsenv.bat
- vscmd.bat

## Build prerequisites

Canonical helper:
install_dev_tools.bat

Toolchain includes:
- Visual Studio 2026
- Desktop development with C++
- WinUI application development
- MSBuild
- LLVM / clang-cl tooling
- Windows 11 SDK 26100
- .NET 8 runtime
- .NET 10 runtime
- gcloud for the binary cache
- uv for Python dependency management

## Initial setup

Typical setup:
git submodule init
git submodule update
setup_orion_gtk_submodule.bat
update_core_module.bat

Then open:
Orion.slnx

## Canonical command-line build/test

ci\build_debug.cmd
ci\build_release.cmd
ci\unittest.cmd

## WebKit build system

WebKit is provided through a custom vcpkg overlay port:
ports/webkit-win/

Important files:
- ports/webkit-win/portfile.cmake
- ports/webkit-win/WEBKIT_REF
- ports/webkit-win/webkit-options.cmake
- ports/webkit-win/vcpkg.json

The project uses a GCS binary cache:
gs://kagi-orion-windows-artifacts/

Typical authentication:
gcloud auth login

If a cached WebKit build is available, it downloads quickly.
If not, the repository documentation warns that a full source build can take roughly 3.5 hours.

Local WebKit iteration:
- clone WebKit to ../webkit/
- use LocalDebug
- OrionEngineWK pre-build invokes scripts/wk_local_build.py.cmd

## CEF setup

CEF is provisioned by OrionCefSetup.
Version/mode is pinned in:
vendor/CEF_VERSION

CEF runtime lands under:
vendor/cef/

## Python tooling

Python dependencies are managed with uv.

Typical invocation:
uv run python scripts/script_name.py

Several scripts use the polyglot .py.cmd pattern.

## vcpkg dependencies

Root manifest currently lists:
- webkit-win
- libuv
- libzip
- pugixml
- reflectcpp
- sqlite3
- zlib
- curl with libressl

Overrides:
- ngtcp2 1.12.0
- reflectcpp 0.24.0

## Build configurations

- Debug
- LocalDebug
- Release
- Release-Packaged

Release-Packaged maps native configuration to Release.
LocalDebug maps native configuration to Debug, while preserving LocalDebug for the WebKit plugin.

## Implemented browser areas

Tabs/windows:
- multiple windows
- tab groups
- nested tab tree
- pinned tabs
- tab thumbnails
- tab overview
- recently closed tabs/windows
- reopen closed
- undo/redo tab close
- shared pinned tabs
- fullscreen

Profiles:
- multiple profiles
- rename/recolor/re-icon
- per-profile shortcut
- snapshots
- per-profile single-instance process

Navigation:
- load/reload
- bypass-cache reload
- back/forward
- configurable search engine
- user agent controls
- JavaScript enable/disable
- minimum font size
- custom navigation error pages
- PDF viewing

History:
- visit recording
- grouped history
- search
- delete
- clear all

Bookmarks:
- bookmark tree
- folders
- move/rename/delete
- bookmark bar
- current-page bookmarking
- recently bookmarked menu

Reading list:
- add
- mark read/unread
- delete
- library/sidebar

Downloads:
- downloads page
- progress
- cancel/restart
- history/delete
- configurable download folder
- ask-where-to-save

Passwords/autofill:
- password manager UI
- save-password prompt
- credential autofill
- never-save-per-site
- CSV password import
- Windows DPAPI encryption

Web platform:
- find in page
- Web Inspector
- HTTP auth prompts
- popup blocking
- context menus
- Blink camera/mic/screen-share prompts
- WebKit notifications with Windows toast integration

Appearance/settings:
- light/dark/system theme
- per-site settings
- settings categories
- customizable toolbar

Privacy/data:
- cookie controls
- tracking prevention
- per-site permissions
- profile data export/import

## Known missing or partial features

Browsing modes:
- Private / incognito windows are not wired to the UI
- Focus / guest windows missing

Page tools:
- page zoom UI wiring incomplete
- WebKit printing not implemented
- spell/grammar checking missing
- translation missing
- screenshots missing
- browser-level picture-in-picture control missing
- reader mode not exposed
- install-site-as-app / PWA missing
- notes/page tweaks/QR/summarize-page missing

Import/export:
- bookmark export stub
- bookmark HTML import disabled
- password export CSV stub
- Export as PDF stub

Address bar:
- search suggestions/autocomplete not wired

Permissions:
- geolocation prompts missing
- WebKit camera/mic/screen-share prompts missing

Tabs/windows:
- mute tab
- mute other tabs
- duplicate tab
- suspend tab
- move tab to new window
- merge all windows
- close window/all windows/tabs to left menu actions
- Low Power Mode backend not wired

Sync:
- cross-device cloud sync is not functional
- local folder export/import exists

Developer tooling:
- WebDriver / WebDriver BiDi is design-only
- no implemented automation endpoint
- several standalone developer panels disabled

Other:
- Set as default browser
- Reset Orion backend action
- Blink JS alert/confirm/prompt routing
- in-app update check
- profile create/delete from menu
- notes/dictation/macOS-style text services

## WebExtension state

WebExtensions currently work only on WebKit and remain partial.

Implemented areas include some support for:
- browser.storage
- browser.alarms
- browser.i18n
- browser.notifications

Important missing areas:
- content_scripts injection
- background pages
- popup windows
- toolbar buttons/badges
- browser.tabs
- browser.windows
- browser.webNavigation
- browser.webRequest
- browser.contextMenus
- browser.browserAction
- browser.runtime messaging

Blink/CEF extension runtime is not currently functional.

## Documentation map

docs/:
- manually maintained docs
- includes web_extensions.md

docs_ai/:
- cef_perf.md
- extension_testing_research.md
- msbuild_custom_build_steps.md
- orion_architecture.md
- profile_storage.md
- web_extensions_porting.md
- webdriver_bidi_design.md
- webkit_c_api_refcounting.md

Important reading before changes:
- docs_ai/orion_architecture.md before adding frontend classes
- docs_ai/web_extensions_porting.md before changing extension code
- docs_ai/webkit_c_api_refcounting.md before changing WebKit C API reference handling
- docs_ai/msbuild_custom_build_steps.md before changing custom build steps/runtime-file items
- docs_ai/profile_storage.md before changing profile/settings storage

## Search / repository safety notes

The repository's own guidance warns against whole-project recursive searches.

Avoid recursive searches in:
- external/
- vendor/
- publish/
- vcpkg_installed/
- x64/
- bin/
- obj/

Search specific subdirectories instead.

## Current fork state

User fork:
dragon26-26/orion-windows

Source:
kagisearch/orion-windows

Working branch:
custom-build

main:
preserved and unmodified at the time this snapshot was created

## First planned modification

Initial target:
Private / incognito window support

Reason:
The repository documentation states that the data model already supports private windows but the command is disabled, making it a practical first feature to wire while keeping the change isolated and reversible.

## Preservation note

This snapshot is informational. The repository itself remains the source of truth. If code and this document disagree, trust the code and update this snapshot.

No passwords, authentication tokens, secrets, browser cookies, or account credentials are included in this file.
