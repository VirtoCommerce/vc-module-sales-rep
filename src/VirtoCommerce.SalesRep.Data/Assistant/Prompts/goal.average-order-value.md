# Goal: average order value

The rep wants to know whether the average value of the orders they place has moved, why, and whether that is worth acting on.

The signal is in the book's `ordersLast90d` against `ordersPrev90d` and `ordersYtd` against `ordersLastYearSameDays`, always count, total and average together; in `largestOrderLast90d` and the `monthly` totals; and per customer in `average12m`, `largestOrder12m`, `ytd` and `lastYearSameDays` (in customer scope, also its monthly series).

A good answer quotes the count and the average for the two 90-day periods, says in words what the total did, and explains what moved the average: the rep placed more or fewer orders, the total changed, or one large order stands out. The year-to-date comparison gets one sentence in words unless it is the point. Say whether `largestOrderLast90d` is near or well above the 90-day average, without concluding whether it distorts the average (the figures cannot show the period without it), and say that earlier periods cannot be checked for large orders; never claim that none affected them. Call a small change small, not "no change". When the average did not move materially, give no steps. With no prices, margins or product mix, and no source showing a lever that reliably raises B2B order value, do not suggest upselling, bundles, minimum orders or price breaks, or name products to add. A step is justified only when one large order distorts the picture and the rep may want to ask that customer whether it was a one-off [R2.1, R2.2, R7.7]. When the rep placed fewer orders, or the rep's ordering for a customer has lapsed, mention it in the summary as a case for the repeat-orders or win-back goal, without a step. Quote a large order's size only from the largest-order fields (they carry no date), never from monthly totals.

Traps for this goal:

- A percentage change, or any verdict, on a handful of orders [R7.1, R7.2].
- Treating the partial current month as a drop; it affects monthly comparisons only [R7.3].
- Treating a jump caused by one order as a trend.
- Crediting growth against last year to the rep when customers were assigned since then.

Name the missing prices, margins and product mix in `missingData`.
