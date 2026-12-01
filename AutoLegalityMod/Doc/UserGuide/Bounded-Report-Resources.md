# Bounded report resource references

Sprite lookup caches retain at most 4,096 borrowed bitmap references (FIFO), independently of row count. Eviction does not dispose borrowed images. Image encoding, Markdown assets and standalone PDF reference lookups use weak keys; stable content hashes and output media IDs remain strongly retained so repeated content is deduplicated even after an original image is collected. The existing encoded PNG payload budget is unchanged.

This is not a whole-process memory bound. Distinct media metadata, icons, native PDF images, materialized records and the joint spool's borrowed image reference table can still retain resources. The cache assumes source resource bitmaps are immutable during an export, as before. Evicted sprites may be regenerated and re-encoded, trading CPU time for reduced retention.

Tests cover lookup eviction, zero capacity, borrowed image ownership, weak reference collection and stable content deduplication. The existing lazy-input workflow now defaults to 2,000,000 entries for pull requests while preserving the manual 1,100,000/2,000,000 choice; both plain and late dynamic field configurations verify every row, sequence number, and string reference.
