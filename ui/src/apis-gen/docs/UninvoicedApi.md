# UninvoicedApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**accountsetsAccountSetIdUninvoicedDeletePost**](UninvoicedApi.md#accountsetsaccountsetiduninvoiceddeletepost) | **POST** /accountsets/{accountSetId}/uninvoiced/delete |  |
| [**accountsetsAccountSetIdUninvoicedGet**](UninvoicedApi.md#accountsetsaccountsetiduninvoicedget) | **GET** /accountsets/{accountSetId}/uninvoiced |  |
| [**accountsetsAccountSetIdUninvoicedIdDelete**](UninvoicedApi.md#accountsetsaccountsetiduninvoicediddelete) | **DELETE** /accountsets/{accountSetId}/uninvoiced/{id} |  |
| [**accountsetsAccountSetIdUninvoicedIdGet**](UninvoicedApi.md#accountsetsaccountsetiduninvoicedidget) | **GET** /accountsets/{accountSetId}/uninvoiced/{id} |  |
| [**accountsetsAccountSetIdUninvoicedIdPut**](UninvoicedApi.md#accountsetsaccountsetiduninvoicedidput) | **PUT** /accountsets/{accountSetId}/uninvoiced/{id} |  |
| [**accountsetsAccountSetIdUninvoicedIdStatusPost**](UninvoicedApi.md#accountsetsaccountsetiduninvoicedidstatuspost) | **POST** /accountsets/{accountSetId}/uninvoiced/{id}/status |  |
| [**accountsetsAccountSetIdUninvoicedIdVoucherPost**](UninvoicedApi.md#accountsetsaccountsetiduninvoicedidvoucherpost) | **POST** /accountsets/{accountSetId}/uninvoiced/{id}/voucher |  |
| [**accountsetsAccountSetIdUninvoicedPost**](UninvoicedApi.md#accountsetsaccountsetiduninvoicedpost) | **POST** /accountsets/{accountSetId}/uninvoiced |  |
| [**accountsetsAccountSetIdUninvoicedSummaryGet**](UninvoicedApi.md#accountsetsaccountsetiduninvoicedsummaryget) | **GET** /accountsets/{accountSetId}/uninvoiced/summary |  |
| [**accountsetsAccountSetIdUninvoicedVouchersPost**](UninvoicedApi.md#accountsetsaccountsetiduninvoicedvoucherspost) | **POST** /accountsets/{accountSetId}/uninvoiced/vouchers |  |



## accountsetsAccountSetIdUninvoicedDeletePost

> BulkUninvoicedResultDto accountsetsAccountSetIdUninvoicedDeletePost(accountSetId, bulkDeleteUninvoicedRequest)



### Example

```ts
import {
  Configuration,
  UninvoicedApi,
} from '';
import type { AccountsetsAccountSetIdUninvoicedDeletePostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new UninvoicedApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // BulkDeleteUninvoicedRequest
    bulkDeleteUninvoicedRequest: ...,
  } satisfies AccountsetsAccountSetIdUninvoicedDeletePostRequest;

  try {
    const data = await api.accountsetsAccountSetIdUninvoicedDeletePost(body);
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
| **bulkDeleteUninvoicedRequest** | [BulkDeleteUninvoicedRequest](BulkDeleteUninvoicedRequest.md) |  | |

### Return type

[**BulkUninvoicedResultDto**](BulkUninvoicedResultDto.md)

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


## accountsetsAccountSetIdUninvoicedGet

> Array&lt;UninvoicedDocDto&gt; accountsetsAccountSetIdUninvoicedGet(accountSetId, direction, startDate, endDate, status)



### Example

```ts
import {
  Configuration,
  UninvoicedApi,
} from '';
import type { AccountsetsAccountSetIdUninvoicedGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new UninvoicedApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    direction: 56,
    // Date (optional)
    startDate: 2013-10-20,
    // Date (optional)
    endDate: 2013-10-20,
    // number (optional)
    status: 56,
  } satisfies AccountsetsAccountSetIdUninvoicedGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdUninvoicedGet(body);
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
| **direction** | `number` |  | [Optional] [Defaults to `undefined`] |
| **startDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **endDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **status** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**Array&lt;UninvoicedDocDto&gt;**](UninvoicedDocDto.md)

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


## accountsetsAccountSetIdUninvoicedIdDelete

> accountsetsAccountSetIdUninvoicedIdDelete(accountSetId, id)



### Example

```ts
import {
  Configuration,
  UninvoicedApi,
} from '';
import type { AccountsetsAccountSetIdUninvoicedIdDeleteRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new UninvoicedApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdUninvoicedIdDeleteRequest;

  try {
    const data = await api.accountsetsAccountSetIdUninvoicedIdDelete(body);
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
| **id** | `string` |  | [Defaults to `undefined`] |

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


## accountsetsAccountSetIdUninvoicedIdGet

> UninvoicedDocDto accountsetsAccountSetIdUninvoicedIdGet(accountSetId, id)



### Example

```ts
import {
  Configuration,
  UninvoicedApi,
} from '';
import type { AccountsetsAccountSetIdUninvoicedIdGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new UninvoicedApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdUninvoicedIdGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdUninvoicedIdGet(body);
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
| **id** | `string` |  | [Defaults to `undefined`] |

### Return type

[**UninvoicedDocDto**](UninvoicedDocDto.md)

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


## accountsetsAccountSetIdUninvoicedIdPut

> UninvoicedDocDto accountsetsAccountSetIdUninvoicedIdPut(accountSetId, id, saveUninvoicedDocRequest)



### Example

```ts
import {
  Configuration,
  UninvoicedApi,
} from '';
import type { AccountsetsAccountSetIdUninvoicedIdPutRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new UninvoicedApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // SaveUninvoicedDocRequest
    saveUninvoicedDocRequest: ...,
  } satisfies AccountsetsAccountSetIdUninvoicedIdPutRequest;

  try {
    const data = await api.accountsetsAccountSetIdUninvoicedIdPut(body);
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
| **id** | `string` |  | [Defaults to `undefined`] |
| **saveUninvoicedDocRequest** | [SaveUninvoicedDocRequest](SaveUninvoicedDocRequest.md) |  | |

### Return type

[**UninvoicedDocDto**](UninvoicedDocDto.md)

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


## accountsetsAccountSetIdUninvoicedIdStatusPost

> UninvoicedDocDto accountsetsAccountSetIdUninvoicedIdStatusPost(accountSetId, id, changeUninvoicedStatusRequest)



### Example

```ts
import {
  Configuration,
  UninvoicedApi,
} from '';
import type { AccountsetsAccountSetIdUninvoicedIdStatusPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new UninvoicedApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // ChangeUninvoicedStatusRequest
    changeUninvoicedStatusRequest: ...,
  } satisfies AccountsetsAccountSetIdUninvoicedIdStatusPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdUninvoicedIdStatusPost(body);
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
| **id** | `string` |  | [Defaults to `undefined`] |
| **changeUninvoicedStatusRequest** | [ChangeUninvoicedStatusRequest](ChangeUninvoicedStatusRequest.md) |  | |

### Return type

[**UninvoicedDocDto**](UninvoicedDocDto.md)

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


## accountsetsAccountSetIdUninvoicedIdVoucherPost

> UninvoicedVoucherResultDto accountsetsAccountSetIdUninvoicedIdVoucherPost(accountSetId, id, generateUninvoicedVoucherRequest)



### Example

```ts
import {
  Configuration,
  UninvoicedApi,
} from '';
import type { AccountsetsAccountSetIdUninvoicedIdVoucherPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new UninvoicedApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // GenerateUninvoicedVoucherRequest
    generateUninvoicedVoucherRequest: ...,
  } satisfies AccountsetsAccountSetIdUninvoicedIdVoucherPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdUninvoicedIdVoucherPost(body);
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
| **id** | `string` |  | [Defaults to `undefined`] |
| **generateUninvoicedVoucherRequest** | [GenerateUninvoicedVoucherRequest](GenerateUninvoicedVoucherRequest.md) |  | |

### Return type

[**UninvoicedVoucherResultDto**](UninvoicedVoucherResultDto.md)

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


## accountsetsAccountSetIdUninvoicedPost

> UninvoicedDocDto accountsetsAccountSetIdUninvoicedPost(accountSetId, saveUninvoicedDocRequest)



### Example

```ts
import {
  Configuration,
  UninvoicedApi,
} from '';
import type { AccountsetsAccountSetIdUninvoicedPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new UninvoicedApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // SaveUninvoicedDocRequest
    saveUninvoicedDocRequest: ...,
  } satisfies AccountsetsAccountSetIdUninvoicedPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdUninvoicedPost(body);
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
| **saveUninvoicedDocRequest** | [SaveUninvoicedDocRequest](SaveUninvoicedDocRequest.md) |  | |

### Return type

[**UninvoicedDocDto**](UninvoicedDocDto.md)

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


## accountsetsAccountSetIdUninvoicedSummaryGet

> UninvoicedSummaryDto accountsetsAccountSetIdUninvoicedSummaryGet(accountSetId, direction, startDate, endDate, status)



### Example

```ts
import {
  Configuration,
  UninvoicedApi,
} from '';
import type { AccountsetsAccountSetIdUninvoicedSummaryGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new UninvoicedApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    direction: 56,
    // Date (optional)
    startDate: 2013-10-20,
    // Date (optional)
    endDate: 2013-10-20,
    // number (optional)
    status: 56,
  } satisfies AccountsetsAccountSetIdUninvoicedSummaryGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdUninvoicedSummaryGet(body);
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
| **direction** | `number` |  | [Optional] [Defaults to `undefined`] |
| **startDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **endDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **status** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**UninvoicedSummaryDto**](UninvoicedSummaryDto.md)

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


## accountsetsAccountSetIdUninvoicedVouchersPost

> UninvoicedVoucherBatchResultDto accountsetsAccountSetIdUninvoicedVouchersPost(accountSetId, generateUninvoicedVouchersRequest)



### Example

```ts
import {
  Configuration,
  UninvoicedApi,
} from '';
import type { AccountsetsAccountSetIdUninvoicedVouchersPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new UninvoicedApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // GenerateUninvoicedVouchersRequest
    generateUninvoicedVouchersRequest: ...,
  } satisfies AccountsetsAccountSetIdUninvoicedVouchersPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdUninvoicedVouchersPost(body);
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
| **generateUninvoicedVouchersRequest** | [GenerateUninvoicedVouchersRequest](GenerateUninvoicedVouchersRequest.md) |  | |

### Return type

[**UninvoicedVoucherBatchResultDto**](UninvoicedVoucherBatchResultDto.md)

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

