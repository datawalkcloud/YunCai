# TaxBrowserSnapshotsApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**accountsetsAccountSetIdTaxBrowserSnapshotsDatasetGet**](TaxBrowserSnapshotsApi.md#accountsetsaccountsetidtaxbrowsersnapshotsdatasetget) | **GET** /accountsets/{accountSetId}/tax-browser-snapshots/{dataset} |  |
| [**accountsetsAccountSetIdTaxBrowserSnapshotsDatasetPut**](TaxBrowserSnapshotsApi.md#accountsetsaccountsetidtaxbrowsersnapshotsdatasetput) | **PUT** /accountsets/{accountSetId}/tax-browser-snapshots/{dataset} |  |



## accountsetsAccountSetIdTaxBrowserSnapshotsDatasetGet

> Array&lt;TaxBrowserSnapshotResult&gt; accountsetsAccountSetIdTaxBrowserSnapshotsDatasetGet(accountSetId, dataset, scopes)



### Example

```ts
import {
  Configuration,
  TaxBrowserSnapshotsApi,
} from '';
import type { AccountsetsAccountSetIdTaxBrowserSnapshotsDatasetGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TaxBrowserSnapshotsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    dataset: dataset_example,
    // string (optional)
    scopes: scopes_example,
  } satisfies AccountsetsAccountSetIdTaxBrowserSnapshotsDatasetGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdTaxBrowserSnapshotsDatasetGet(body);
    console.log(data);
  } catch (error) {
    console.error(error);
  }
}

// Run the test
example().catch(console.error);
```

### Parameters


| Name | Type | Description  | Notes |
|------------- | ------------- | ------------- | -------------|
| **accountSetId** | `string` |  | [Defaults to `undefined`] |
| **dataset** | `string` |  | [Defaults to `undefined`] |
| **scopes** | `string` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**Array&lt;TaxBrowserSnapshotResult&gt;**](TaxBrowserSnapshotResult.md)

### Authorization

No authorization required

### HTTP request headers

- **Content-Type**: Not defined
- **Accept**: `text/plain`, `application/json`, `text/json`


### HTTP response details
| Status code | Description | Response headers |
|-------------|-------------|------------------|
| **200** | OK |  -  |

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


## accountsetsAccountSetIdTaxBrowserSnapshotsDatasetPut

> Array&lt;TaxBrowserSnapshotResult&gt; accountsetsAccountSetIdTaxBrowserSnapshotsDatasetPut(accountSetId, dataset, taxBrowserSnapshotSaveRequest)



### Example

```ts
import {
  Configuration,
  TaxBrowserSnapshotsApi,
} from '';
import type { AccountsetsAccountSetIdTaxBrowserSnapshotsDatasetPutRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TaxBrowserSnapshotsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    dataset: dataset_example,
    // TaxBrowserSnapshotSaveRequest
    taxBrowserSnapshotSaveRequest: ...,
  } satisfies AccountsetsAccountSetIdTaxBrowserSnapshotsDatasetPutRequest;

  try {
    const data = await api.accountsetsAccountSetIdTaxBrowserSnapshotsDatasetPut(body);
    console.log(data);
  } catch (error) {
    console.error(error);
  }
}

// Run the test
example().catch(console.error);
```

### Parameters


| Name | Type | Description  | Notes |
|------------- | ------------- | ------------- | -------------|
| **accountSetId** | `string` |  | [Defaults to `undefined`] |
| **dataset** | `string` |  | [Defaults to `undefined`] |
| **taxBrowserSnapshotSaveRequest** | [TaxBrowserSnapshotSaveRequest](TaxBrowserSnapshotSaveRequest.md) |  | |

### Return type

[**Array&lt;TaxBrowserSnapshotResult&gt;**](TaxBrowserSnapshotResult.md)

### Authorization

No authorization required

### HTTP request headers

- **Content-Type**: `application/json`, `text/json`, `application/*+json`
- **Accept**: `text/plain`, `application/json`, `text/json`


### HTTP response details
| Status code | Description | Response headers |
|-------------|-------------|------------------|
| **200** | OK |  -  |

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)

