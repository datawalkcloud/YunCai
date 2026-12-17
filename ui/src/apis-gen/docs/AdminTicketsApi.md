# AdminTicketsApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**adminTicketsGet**](AdminTicketsApi.md#adminticketsget) | **GET** /admin/tickets |  |
| [**adminTicketsIdAttachmentsAttachmentIdGet**](AdminTicketsApi.md#adminticketsidattachmentsattachmentidget) | **GET** /admin/tickets/{id}/attachments/{attachmentId} |  |
| [**adminTicketsIdClosePut**](AdminTicketsApi.md#adminticketsidcloseput) | **PUT** /admin/tickets/{id}/close |  |
| [**adminTicketsIdGet**](AdminTicketsApi.md#adminticketsidget) | **GET** /admin/tickets/{id} |  |
| [**adminTicketsIdReplyPut**](AdminTicketsApi.md#adminticketsidreplyput) | **PUT** /admin/tickets/{id}/reply |  |
| [**adminTicketsIdStartPut**](AdminTicketsApi.md#adminticketsidstartput) | **PUT** /admin/tickets/{id}/start |  |



## adminTicketsGet

> adminTicketsGet(status)



### Example

```ts
import {
  Configuration,
  AdminTicketsApi,
} from '';
import type { AdminTicketsGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminTicketsApi();

  const body = {
    // number (optional)
    status: 56,
  } satisfies AdminTicketsGetRequest;

  try {
    const data = await api.adminTicketsGet(body);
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
| **status** | `number` |  | [Optional] [Defaults to `undefined`] |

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


## adminTicketsIdAttachmentsAttachmentIdGet

> adminTicketsIdAttachmentsAttachmentIdGet(id, attachmentId)



### Example

```ts
import {
  Configuration,
  AdminTicketsApi,
} from '';
import type { AdminTicketsIdAttachmentsAttachmentIdGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminTicketsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    attachmentId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AdminTicketsIdAttachmentsAttachmentIdGetRequest;

  try {
    const data = await api.adminTicketsIdAttachmentsAttachmentIdGet(body);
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
| **id** | `string` |  | [Defaults to `undefined`] |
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


## adminTicketsIdClosePut

> adminTicketsIdClosePut(id)



### Example

```ts
import {
  Configuration,
  AdminTicketsApi,
} from '';
import type { AdminTicketsIdClosePutRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminTicketsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AdminTicketsIdClosePutRequest;

  try {
    const data = await api.adminTicketsIdClosePut(body);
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


## adminTicketsIdGet

> adminTicketsIdGet(id)



### Example

```ts
import {
  Configuration,
  AdminTicketsApi,
} from '';
import type { AdminTicketsIdGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminTicketsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AdminTicketsIdGetRequest;

  try {
    const data = await api.adminTicketsIdGet(body);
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


## adminTicketsIdReplyPut

> adminTicketsIdReplyPut(id)



### Example

```ts
import {
  Configuration,
  AdminTicketsApi,
} from '';
import type { AdminTicketsIdReplyPutRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminTicketsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AdminTicketsIdReplyPutRequest;

  try {
    const data = await api.adminTicketsIdReplyPut(body);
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


## adminTicketsIdStartPut

> adminTicketsIdStartPut(id)



### Example

```ts
import {
  Configuration,
  AdminTicketsApi,
} from '';
import type { AdminTicketsIdStartPutRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminTicketsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AdminTicketsIdStartPutRequest;

  try {
    const data = await api.adminTicketsIdStartPut(body);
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

