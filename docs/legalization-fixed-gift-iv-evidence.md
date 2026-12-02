# LEG-V2-017T — fixed IV evidence before RNG correlation repair

Prior ee177298 fallback baseline 208/208, all eight gift combined tests passed and exact-input quality gate PASS. Source at time of inspection still running.

Pinned Core WC9 GetIVs exposes six explicit fields. Values 0..31 are fixed; larger values are generation rules, not exact individual IV evidence. WC9 IsMatchExact checks nonzero EC and PID rules for relevant PID types. These do not justify guessing an arbitrary historical PID or EC when an encounter match is lost.

Add MatchedGiftFixedIvRepair for already matched native non-egg untracked WC9. Correct at least two mismatched fixed IVs, leave every random/special IV value unchanged. Require full legality, byte-identical serialized gift template, unchanged identity and only IV/checksum semantic delta. Single-IV path remains. New terminal path appended. No RNG search or modification of PID/EC, no arbitrary rerolls. Tests corrupt 2/3 fixed IVs on pinned SL fixture and reject extra ball fault with no mutation. Existing corpus and default strategy retained; tests pending. Next: inspect fixed EC/PID template evidence and correlation diagnostics separately rather than asserting uniqueness from a legal result. Manual UI still pending.
