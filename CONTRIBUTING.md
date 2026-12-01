# Contributing

## Report a problem

Use the GitHub issue template. Include the game and mod versions, the connection method and party size, which player acted, and what each player saw. For a quest issue, include the quest or NPC name. **F9** exports diagnostics. Review excerpts for private information before posting.

## Build and test a change

1. Clone this repository. Install the .NET SDK, PowerShell 7, and Python 3. Use your own Windows game installation and BepInEx 5 for the build references. [Build guide](docs/build-and-release.md)
2. Run the offline checks from the repository root.

   ```powershell
   python tests/Check-Messages.py
   python tests/Check-Translations.py
   ```

3. Use separate game copies and disposable save folders for playtests. For synchronization changes, test host and guest, compare both views, and rejoin if the change persists. [Test guide](docs/testing.md)
4. In your pull request, describe the player-facing change, tests you ran, and any test gaps. Include save migration and protocol changes where they apply.

Keep game binaries and assets, saves, logs, and local configuration out of commits. Contributions use the project's [MIT license](LICENSE).
