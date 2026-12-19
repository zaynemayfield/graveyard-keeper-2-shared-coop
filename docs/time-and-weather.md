# Sleep, time, pause and weather

Co-op sleep restores everyone's energy and uses the game's normal host sleep save.
It does not force the clock ahead to morning.

## Sleep

[CoopSleepSync.cs](../src/GK2Coop/CoopSleepSync.cs) announces bed requests.
With `NightPasses = Everyone`, time stays normal until all connected players are asleep.
With `NightPasses = Host`, the host's bed request puts the party to bed. The host then
waits for actual sleep confirmations before accelerating time. Guests picking bait or
fishing decline that request and can go to bed when ready. Time stays at normal speed
in the meantime.

Every ordinary sleeper has a **Wake up** button, with Escape or controller Back as
alternatives. Waking withdraws that player's vote immediately and stops shared time
acceleration. Other sleepers remain in bed. A guest who cancels host-requested sleep
is not forced back into bed; the host can wake and request sleep again.

Rest ends when every sleeper reports full energy. The native tiredness perk is cleared
at full energy, including its normal insanity reduction. The host performs the normal
sleep save. Guests keep their own inventory and energy and do not save the host world.

The co-op HUD and Wake up panel show the sleeping count and name the players still
awake. When shared rest starts, they name the players whose energy is still filling.
The display clears when everyone wakes. The host sends the current tally to new guests.

Scripted tutorial sleep retains the native timer and completion callback, including
`AfterSleep`: viewers cannot vote from beds while watching that scene. The ordinary
Wake up panel is hidden during scripted sleep.

`Sleep.v3` carries asleep, full-energy and cancellation flags. `Night.v3` carries the
host's waiting/resting/completed/put-to-bed phase plus day and time. `SleepStatus.v1`
carries the phase, sleeping count and IDs of the players still awake or restoring
energy. F9 includes sleep votes, full-energy status and the active story.

## Clock

The host sends its time every 5 s; see [session](session.md). Day changes are written directly,
because the game's `AddToDay` also runs the host-side end-of-day updates of vendors and the town.

## Pause

[CoopPauseSync.cs](../src/GK2Coop/CoopPauseSync.cs): during a session, `MainGame.PauseGame` is
skipped, so a player in a menu or window does not stop the world for the others.

## Weather

[CoopWeatherSync.cs](../src/GK2Coop/CoopWeatherSync.cs). The weather picks its next state at
random when a phase ends, so each machine rolled its own. Only the host rolls; it sends its
weather state when it changes and to anyone who joins (`Weather`). Joiners enter that state
through `WeatherSystem.SetWeatherState`, which also switches rain, fog and wind.

## Messages

`GK2Coop.Sleep.v3` (joiner → host), `GK2Coop.Night.v3` (host → joiners),
`GK2Coop.SleepStatus.v1` (host → joiners),
`GK2Coop.Weather.v1` (host → joiners).

## Settings

`[Coop] NightPassesWhenAllSleep` (true), `ShareWeather` (true); `[Network] NightPasses`
(Everyone); `[Session] ClockSync` (true).

## Tests

The 0.66.6 integration checks exercise the visible Wake up button on host and guest,
cancellation before and during acceleration, host-requested sleep cancellation,
full-energy completion before morning, native tiredness removal and host saves.
Three actual processes also verify that rest waits for the third member.


Regression runs `sleep`, `pausesync` (Full), `world` (weather).
