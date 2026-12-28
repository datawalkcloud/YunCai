# AssetCardAttachmentsApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsAttachmentIdDelete**](AssetCardAttachmentsApi.md#accountsetsaccountsetidfixedassetscardsassetidattachmentsattachmentiddelete) | **DELETE** /accountsets/{accountSetId}/fixedassets/cards/{assetId}/attachments/{attachmentId} |  |
| [**accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsAttachmentIdGet**](AssetCardAttachmentsApi.md#accountsetsaccountsetidfixedassetscardsassetidattachmentsattachmentidget) | **GET** /accountsets/{accountSetId}/fixedassets/cards/{assetId}/attachments/{attachmentId} |  |
| [**accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsGet**](AssetCardAttachmentsApi.md#accountsetsaccountsetidfixedassetscardsassetidattachmentsget) | **GET** /accountsets/{accountSetId}/fixedassets/cards/{assetId}/attachments |  |
| [**accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsPost**](AssetCardAttachmentsApi.md#accountsetsaccountsetidfixedassetscardsassetidattachmentspost) | **POST** /accountsets/{accountSetId}/fixedassets/cards/{assetId}/attachments |  |



## accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsAttachmentIdDelete

> accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsAttachmentIdDelete(accountSetId, assetId, attachmentId)



### Example

```ts
import {
  Configuration,
  AssetCardAttachmentsApi,
} from '';
import type { AccountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsAttachmentIdDeleteRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AssetCardAttachmentsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    assetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    attachmentId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsAttachmentIdDeleteRequest;

  try {
    const data = await api.accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsAttachmentIdDelete(body);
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
| **assetId** | `string` |  | [Defaults to `undefined`] |
| **attachmentId** | `string` |  | [Defaults to `undefined`] |

### Return type

`void` (Empty response body)

### Authorization

No authorization required

### HTTP request headers

- **Content-Type**: Not defined
- **Accept**: Not defined


### HTTP response details
| Status code | Description | Response headers |
|-------------|-------------|------------------|
| **200** | OK |  -  |

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


## accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsAttachmentIdGet

> accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsAttachmentIdGet(accountSetId, assetId, attachmentId)



### Example

```ts
import {
  Configuration,
  AssetCardAttachmentsApi,
} from '';
import type { AccountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsAttachmentIdGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AssetCardAttachmentsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    assetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    attachmentId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsAttachmentIdGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsAttachmentIdGet(body);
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
| **assetId** | `string` |  | [Defaults to `undefined`] |
| **attachmentId** | `string` |  | [Defaults to `undefined`] |

### Return type

`void` (Empty response body)

### Authorization

No authorization required

### HTTP request headers

- **Content-Type**: Not defined
- **Accept**: Not defined


### HTTP response details
| Status code | Description | Response headers |
|-------------|-------------|------------------|
| **200** | OK |  -  |

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


## accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsGet

> Array&lt;AssetCardAttachmentDto&gt; accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsGet(accountSetId, assetId)



### Example

```ts
import {
  Configuration,
  AssetCardAttachmentsApi,
} from '';
import type { AccountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AssetCardAttachmentsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    assetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsGet(body);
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
| **assetId** | `string` |  | [Defaults to `undefined`] |

### Return type

[**Array&lt;AssetCardAttachmentDto&gt;**](AssetCardAttachmentDto.md)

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


## accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsPost

> AssetCardAttachmentDto accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsPost(accountSetId, assetId, file)



### Example

```ts
import {
  Configuration,
  AssetCardAttachmentsApi,
} from '';
import type { AccountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AssetCardAttachmentsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    assetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // Blob (optional)
    file: BINARY_DATA_HERE,
  } satisfies AccountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdFixedassetsCardsAssetIdAttachmentsPost(body);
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
| **assetId** | `string` |  | [Defaults to `undefined`] |
| **file** | `Blob` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**AssetCardAttachmentDto**](AssetCardAttachmentDto.md)

### Authorization

No authorization required

### HTTP request headers

- **Content-Type**: `multipart/form-data`
- **Accept**: `text/plain`, `application/json`, `text/json`


### HTTP response details
| Status code | Description | Response headers |
|-------------|-------------|------------------|
| **200** | OK |  -  |

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)

