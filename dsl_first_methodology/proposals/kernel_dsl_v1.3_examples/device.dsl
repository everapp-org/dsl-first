// device.dsl - Kernel DSL v1.3 proposal example (device domain).
// A state with no value (`none`), wire values with a hyphen, and a wildcard
// source with one explicit row that replaces a row of the wildcard.

domain Devices {
    level domain {
        model Door {
            fields {
                id: DoorId
                lock_status: LockStatus?
            }
            states in lock_status {
                Unknown = none
                Locked = "locked"
                Unlocked = "unlocked"
                ForcedOpen = "forced-open"
            }
            initial Unknown
            transitions {
                Unknown -> Locked on report(value)
                Unknown -> Unlocked on report(value)
                Locked -> Unlocked on unlock
                    if badge_is_valid
                Unlocked -> Locked on lock
                // An alarm resets every state to Unknown.
                * -> Unknown on reset
                // This row replaces the row `ForcedOpen -> Unknown on reset` of the wildcard.
                ForcedOpen -> Unknown on reset
                    if alarm_is_acknowledged
                Locked -> ForcedOpen on sensorOpen
                    emits DoorForced
            }
            invariants {
                A door is ForcedOpen only after an open signal while Locked.
            }
        }
    }
}
