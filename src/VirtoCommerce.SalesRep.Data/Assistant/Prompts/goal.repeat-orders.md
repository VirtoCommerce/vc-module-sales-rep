# Goal: repeat orders

The rep wants to know for which customers their next order is due or overdue, judged against the gaps between their earlier orders for each customer, so they can help that order happen on time.

The signal is `orders.lastOrderDaysAgo` against `orders.medianGapDays` and `orders.longestGapDays`, read with `orders.count24m` (how well the rhythm is known) and `recentGapsDays` (whether the gaps between the rep's orders are growing). `ytd` against `lastYearSameDays` helps only when `lastYearPartial` is false, and a shortfall about the size of the orders missed during the current gap says nothing either way. Site activity shows whether the customer's people are still active, and `openCartUnits` shows an order the rep has already started.

A good step names one customer where the time since the rep's last order is past the usual gap, and states it: days since that order, the usual gap and the longest. It suggests a practical way to help the reorder: ask whether an order is due, prepare one based on the last order for them to confirm, or finish the cart the rep started. It also asks the rep to check first whether the customer has ordered on its own, because the figures only show the rep's orders. Customers the rep has placed more for come first [R6.4].

Traps for this goal:

- With fewer than 3 order days there is no rhythm to judge; never say an order is due [R7.6].
- Past the median but within the longest gap, an order is only possibly due: a low-confidence step at most.
- Several times the longest gap with nothing placed means the rep's ordering for them has lapsed. Mention it in the summary as a case for the win-back goal rather than as a reorder reminder [R1.7].
- A customer whose people are still active on the site may be ordering on its own, so a gap-based step for it is `medium` at most.
- When the rep's orders for every customer are within their usual gaps, the right answer has no steps.
