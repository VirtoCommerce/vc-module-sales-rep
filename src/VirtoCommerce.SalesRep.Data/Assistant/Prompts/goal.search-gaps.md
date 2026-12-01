# Goal: search gaps

The rep wants to know what their customers look for in the store and do not find, so they can help them get it.

The signal is in each customer's `searchTerms`, and in the book's `searchTerms`, which show demand across all customers without saying who searched. A `minResults` of 0 marks a term where at least one search returned nothing. `count` and `lastDaysAgo` show how persistent and recent the need is, and `viewedProducts` can show what they looked at instead. A `minResults` of `null` means no result count was kept: do not call that term a failed search; at most treat it, when searched repeatedly, as a sign of demand [R4.2]. With `activitySource` `none` there is nothing to analyse: give no steps and say in `missingData` that site activity is not collected.

A good step covers one customer and one term, or a few related terms; a step on a book-level term has `customerRef` null unless the term also appears in one customer's list. It asks the rep to search the catalogue for the term and its variants: part numbers with and without separators, the full form of abbreviations, other units. If the product exists, the rep sends the link; if not, a close alternative or an honest answer. Either way, the rep can pass the term to the team that manages the catalogue [R4.1, R4.4, R4.5]. Terms searched repeatedly and recently come first [R4.2]. Part numbers matter most [R4.4].

Traps for this goal:

- Claiming the store does not carry a product. You cannot see the catalogue.
- Claiming every search failed when `minResults` is 0.
- Building a step on a single search [R7.1].
- Treating a viewed product as the item that was searched for.
