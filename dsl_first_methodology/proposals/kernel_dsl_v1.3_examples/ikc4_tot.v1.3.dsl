// ikc4_tot.v1.3.dsl - the IKC4 model dsl/tot.dsl (2026-12-06), written in the
// Kernel DSL v1.3 proposal syntax. This is evidence for the proposal, not a part
// of the grammar. The v1.2 file has 99 transitions in 197 lines. This file gives
// the same 99 rows after the expansion of `*` (the check in the proposal compares them).
//
// The IKC4 conventions of the v1.2 file that this file does not need:
//   - initial state = the first state      -> `initial Unset`
//   - wire value = kebab-case of the name  -> `MainLine = "main-line"`
//   - `Unset` = the absent value           -> `Unset = none`
//   - state field = `status` or `*_state`  -> `states in status`
// The conventions that stay: a condition is a named predicate, and a `do` name
// is a host action. v1.3 makes both a part of the specification (section 3.4).

domain Tot {
    description "Conversational Tree of Thought: turn status and companion review state."

    level domain {
        model TotTurn {
            description "A node of a ToT outline. Its status is the `@status:` token of the outline line."
            fields {
                id: NodeId
                status: TurnStatus?
            }
            states in status {
                Unset = none
                Pending = "pending"
                Open = "open"
                MainLine = "main-line"
                Explored = "explored"
                Abandoned = "abandoned"
            }
            initial Unset
            transitions {
                // add_turn: the node takes the `status` of the call.
                Unset -> Unset on add_turn(status)
                Unset -> Pending on add_turn(status)
                    if epic_allows_pending
                Unset -> Open on add_turn(status)
                Unset -> MainLine on add_turn(status)
                Unset -> Explored on add_turn(status)
                Unset -> Abandoned on add_turn(status)
                Unset -> Open on create_tree
                    if tree_is_epic
                    else Pending
                Unset -> Unset on bring_back(status)
                Unset -> Pending on bring_back(status)
                Unset -> Open on bring_back(status)
                Unset -> MainLine on bring_back(status)
                Unset -> Explored on bring_back(status)
                Unset -> Abandoned on bring_back(status)
                Unset -> Pending on request_review
                Unset -> Open on request_review
                Pending -> Abandoned on terminate_queue
                Unset -> Open on terminate_queue
                * -> Open on write_review
                MainLine -> Explored on sibling_main_line
                // append_reply: every state to every state except Unset.
                * -> Pending on append_reply(status)
                * -> Open on append_reply(status)
                * -> MainLine on append_reply(status)
                    do demote_sibling_main_line
                * -> Explored on append_reply(status)
                * -> Abandoned on append_reply(status)
                // set_node_meta: the manual override. Every state to every state.
                * -> Unset on set_node_meta(status)
                * -> Pending on set_node_meta(status)
                    if epic_allows_pending
                * -> Open on set_node_meta(status)
                * -> MainLine on set_node_meta(status)
                    do demote_sibling_main_line
                * -> Explored on set_node_meta(status)
                * -> Abandoned on set_node_meta(status)
            }
            invariants {
                A line head has at most one MainLine child after append_reply and set_node_meta.
                A node in an epic is Pending only when the epic has a counterpart assistant.
                A review request (kind review-request) is Pending until a runner claims it, then Open.
            }
        }

        model EpicReview {
            description "The companion review state of an epic, as the roll-up of tot.get_epic shows it."
            fields {
                epic_id: NodeId
                request_state: ReviewState
            }
            states in request_state { None = "none", Requested = "requested", Running = "running" }
            initial None
            transitions {
                None -> Requested on request_review
                None -> Requested on append_reply
                    if reply_in_child_tot
                Requested -> Requested on request_review
                Requested -> Requested on append_reply
                    if reply_in_child_tot
                Requested -> Running on set_node_meta(status)
                    if claims_request   // the companion runner claims the request
                Running -> Running on request_review
                Running -> Running on append_reply
                    if reply_in_child_tot
                Requested -> None on write_review
                Running -> None on write_review
                    if no_request_waits
                    else Requested
            }
            invariants {
                An epic has at most one review request that waits (Pending).
                A running request does not block a new request.
            }
        }
    }
}
