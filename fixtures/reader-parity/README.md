# Reader parity fixtures

`tickets.json` is a set of Jira tickets, as the reader's ticket source returns them, chosen to hit
every allowlist rule: unlisted fields, wrong types and shapes, sentinel text, edge values, unknown
formats, missing properties and bad keys. `expected-snapshot.json` is exactly what the original
Python reader (`reader/teamfloor/snapshot.py` at `9b1fdf9`) built from them, at the `now` and
`site` in `tickets.json`.

The C# reader's tests build a snapshot from `tickets.json` and require it to be JSON-equal to
`expected-snapshot.json`. Don't regenerate the expected file from the C# reader: it is the record of
what the Python reader did, which the port has to match. Change it only on purpose, together with
the allowlist, and say so in the PR.
