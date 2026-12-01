# Bodies and autopsy

Players can open a grave or autopsy table at the same time. A player can start an
operation and another player can finish it.

- The host accepts a corpse transfer while the expected body and destination are
  still available. A successful move keeps the body and its nested item IDs.
- The host updates the table and grave state for every player. A window that is
  already open redraws when the table changes.
- Either player can carry a body to an embalming table or take it off. The host
  matches the body ID and reagent against the native treatment, charges one
  reagent when it starts, and publishes the treated body.
- Shared autopsy progress uses the game's tools and recipe. The player who
  completes an extraction receives the extracted item if it fits in their bag.
- Organ insertions and replacements use the same shared queue. The host checks
  the body's organ slot and charges the selected organ when the job starts.
  On a replacement the host checks the ID of the organ already in the body.
- The host recognizes the tutorial's native placement, burial and grave marker
  objectives from the resulting world state.
- When the game replaces a grave at the same tile during work, the host shares
  the new stage and its body together. The old stage's removal does not replay
  against the new grave.

The gameplay check in Check-GuestGrave verifies pickup and handoff, shared table
access, autopsy work from each side, burial and grave markers.
