// invoice.dsl - Kernel DSL v1.3 proposal example (billing domain).
// It uses each v1.3 addition once: `states in`, state values, `initial`,
// `final`, a wildcard source, comments after a condition and after an invariant.

domain Billing {
    level domain {
        model Invoice {
            description "One invoice, from draft to paid or void."
            fields {
                id: InvoiceId
                state: InvoiceState
                total: Money
            }
            states in state { Draft = "draft", Sent = "sent", Paid = "paid", Void = "void" }
            initial Draft
            final Paid, Void
            transitions {
                Draft -> Sent on send
                    emits InvoiceSent
                Sent -> Paid on receivePayment(amount)
                    if payment_covers_total   // a named predicate: the host evaluates it
                    else Sent
                    emits InvoicePaid
                // The source `*` is every state that is not final: Draft and Sent.
                * -> Void on cancel
                    emits InvoiceVoided
                    do notify_customer
            }
            invariants {
                // One invariant on each line. A comment is not an invariant.
                total >= 0
                A paid invoice has no open line.   // a comment after an invariant
            }
        }
    }
}
