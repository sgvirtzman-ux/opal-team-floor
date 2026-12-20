"""The snapshot in Azure Blob Storage, written with the Function's managed identity.

No key and no SAS: DefaultAzureCredential is the managed identity in Azure and
your own `az login` on a laptop. The identity needs Storage Blob Data
Contributor on the container, and nothing more.
"""

from azure.core.exceptions import AzureError, ResourceNotFoundError
from azure.identity import DefaultAzureCredential
from azure.storage.blob import BlobClient, ContentSettings

from .store import StoreError


class BlobStore:
    def __init__(self, config, credential=None):
        if not config.blob_account_url:
            raise StoreError("BLOB_ACCOUNT_URL is not set")
        if not config.blob_prefix:
            raise StoreError("BLOB_PREFIX is not set (the secret path the pages live under)")
        self._blob = BlobClient(account_url=config.blob_account_url, container_name=config.blob_container,
                                blob_name=config.blob_name, credential=credential or DefaultAzureCredential())

    def get(self):
        try:
            return self._blob.download_blob().readall()
        except ResourceNotFoundError:
            return None
        except AzureError as e:
            raise StoreError(f"can't read the snapshot blob ({type(e).__name__})") from None

    def put(self, data):
        try:
            self._blob.upload_blob(data, overwrite=True, content_settings=ContentSettings(
                content_type="application/json", cache_control="no-cache"))
        except AzureError as e:
            raise StoreError(f"can't write the snapshot blob ({type(e).__name__})") from None
