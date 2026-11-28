# ZA LiveHex device acceptance (pending hardware)

The existing 344-byte serialized payload, 345-byte write length and 408-byte RAM stride are source assumptions, not verified field semantics. The byte at offset 344 and the 63 trailing bytes must be compared on the actual device before declaring writes safe.

## Read-only acceptance
Use a backup save and a known supported game build. Record game version, botbase version, transport, and 408-byte slot captures for empty and occupied slots. Compare repeated reads for identical data, verify slot spacing and decode the 344-byte portion using PKHeX, record checksum and species. Redact trainer identifiers before sharing. Do not use a zero buffer as proof of a valid slot. Record whether the byte at 344 changes between empty and occupied, and whether trailing bytes vary by slot or game state.

## Write acceptance (only after read-only evidence)
Use a disposable offline save and non-protected slot. Test controlled single-slot round trip, preserve unrelated bytes, verify adjacent slots unchanged and read back after a normal save/reload. Do not test whole-box writes until per-slot layout and occupancy semantics have been verified. No physical device is available in this CI; these tests have not been executed.
