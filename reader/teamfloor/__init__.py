"""The team floor's reader: Jira in, one redacted team snapshot out.

Everything in this package is standard library only, so it runs and tests with
no Azure packages installed. The Azure pieces (the Function triggers and the
Blob store) live in function_app.py and teamfloor/azure_store.py.
"""
