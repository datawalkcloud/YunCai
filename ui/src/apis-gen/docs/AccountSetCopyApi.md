# AccountSetCopyApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**accountsetsAccountSetIdCopyJobsJobIdGet**](AccountSetCopyApi.md#accountsetsaccountsetidcopyjobsjobidget) | **GET** /accountsets/{accountSetId}/copy/jobs/{jobId} |  |
| [**accountsetsAccountSetIdCopyJobsJobIdRetryPost**](AccountSetCopyApi.md#accountsetsaccountsetidcopyjobsjobidretrypost) | **POST** /accountsets/{accountSetId}/copy/jobs/{jobId}/retry |  |
| [**accountsetsAccountSetIdCopyJobsPost**](AccountSetCopyApi.md#accountsetsaccountsetidcopyjobspost) | **POST** /accountsets/{accountSetId}/copy/jobs |  |
| [**accountsetsAccountSetIdCopyPost**](AccountSetCopyApi.md#accountsetsaccountsetidcopypost) | **POST** /accountsets/{accountSetId}/copy |  |
| [**accountsetsAccountSetIdCopyPreviewPost**](AccountSetCopyApi.md#accountsetsaccountsetidcopypreviewpost) | **POST** /accountsets/{accountSetId}/copy/preview |  |



## accountsetsAccountSetIdCopyJobsJobIdGet

> CopyJobDto accountsetsAccountSetIdCopyJobsJobIdGet(jobId, accountSetId)



### Example

```ts
import {
  Configuration,
  AccountSetCopyApi,
} from '';
import type { AccountsetsAccountSetIdCopyJobsJobIdGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AccountSetCopyApi();

  const body = {
    // string
    jobId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdCopyJobsJobIdGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdCopyJobsJobIdGet(body);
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
| **jobId** | `string` |  | [Defaults to `undefined`] |
| **accountSetId** | `string` |  | [Defaults to `undefined`] |

### Return type

[**CopyJobDto**](CopyJobDto.md)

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


## accountsetsAccountSetIdCopyJobsJobIdRetryPost

> CopyJobDto accountsetsAccountSetIdCopyJobsJobIdRetryPost(jobId, accountSetId)



### Example

```ts
import {
  Configuration,
  AccountSetCopyApi,
} from '';
import type { AccountsetsAccountSetIdCopyJobsJobIdRetryPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AccountSetCopyApi();

  const body = {
    // string
    jobId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdCopyJobsJobIdRetryPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdCopyJobsJobIdRetryPost(body);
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
| **jobId** | `string` |  | [Defaults to `undefined`] |
| **accountSetId** | `string` |  | [Defaults to `undefined`] |

### Return type

[**CopyJobDto**](CopyJobDto.md)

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


## accountsetsAccountSetIdCopyJobsPost

> CopyJobDto accountsetsAccountSetIdCopyJobsPost(accountSetId, copyAccountSetRequest)



### Example

```ts
import {
  Configuration,
  AccountSetCopyApi,
} from '';
import type { AccountsetsAccountSetIdCopyJobsPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AccountSetCopyApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // CopyAccountSetRequest
    copyAccountSetRequest: ...,
  } satisfies AccountsetsAccountSetIdCopyJobsPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdCopyJobsPost(body);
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
| **copyAccountSetRequest** | [CopyAccountSetRequest](CopyAccountSetRequest.md) |  | |

### Return type

[**CopyJobDto**](CopyJobDto.md)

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


## accountsetsAccountSetIdCopyPost

> CopyAccountSetResultDto accountsetsAccountSetIdCopyPost(accountSetId, copyAccountSetRequest)



### Example

```ts
import {
  Configuration,
  AccountSetCopyApi,
} from '';
import type { AccountsetsAccountSetIdCopyPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AccountSetCopyApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // CopyAccountSetRequest
    copyAccountSetRequest: ...,
  } satisfies AccountsetsAccountSetIdCopyPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdCopyPost(body);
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
| **copyAccountSetRequest** | [CopyAccountSetRequest](CopyAccountSetRequest.md) |  | |

### Return type

[**CopyAccountSetResultDto**](CopyAccountSetResultDto.md)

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


## accountsetsAccountSetIdCopyPreviewPost

> CopyPreviewDto accountsetsAccountSetIdCopyPreviewPost(accountSetId, copyAccountSetRequest)



### Example

```ts
import {
  Configuration,
  AccountSetCopyApi,
} from '';
import type { AccountsetsAccountSetIdCopyPreviewPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AccountSetCopyApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // CopyAccountSetRequest
    copyAccountSetRequest: ...,
  } satisfies AccountsetsAccountSetIdCopyPreviewPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdCopyPreviewPost(body);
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
| **copyAccountSetRequest** | [CopyAccountSetRequest](CopyAccountSetRequest.md) |  | |

### Return type

[**CopyPreviewDto**](CopyPreviewDto.md)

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

