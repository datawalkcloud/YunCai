# AdminTicketsApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**adminTicketsGet**](AdminTicketsApi.md#adminticketsget) | **GET** /admin/tickets |  |
| [**adminTicketsIdAttachmentsAttachmentIdGet**](AdminTicketsApi.md#adminticketsidattachmentsattachmentidget) | **GET** /admin/tickets/{id}/attachments/{attachmentId} |  |
| [**adminTicketsIdClosePut**](AdminTicketsApi.md#adminticketsidcloseput) | **PUT** /admin/tickets/{id}/close |  |
| [**adminTicketsIdGet**](AdminTicketsApi.md#adminticketsidget) | **GET** /admin/tickets/{id} |  |
| [**adminTicketsIdReplyPut**](AdminTicketsApi.md#adminticketsidreplyput) | **PUT** /admin/tickets/{id}/reply |  |
| [**adminTicketsIdRequesterGet**](AdminTicketsApi.md#adminticketsidrequesterget) | **GET** /admin/tickets/{id}/requester |  |
| [**adminTicketsIdRequesterHistoryGet**](AdminTicketsApi.md#adminticketsidrequesterhistoryget) | **GET** /admin/tickets/{id}/requester/history |  |
| [**adminTicketsIdRequesterPhoneGet**](AdminTicketsApi.md#adminticketsidrequesterphoneget) | **GET** /admin/tickets/{id}/requester/phone |  |
| [**adminTicketsIdStartPut**](AdminTicketsApi.md#adminticketsidstartput) | **PUT** /admin/tickets/{id}/start |  |
| [**adminTicketsPageGet**](AdminTicketsApi.md#adminticketspageget) | **GET** /admin/tickets/page |  |
| [**adminTicketsSummaryGet**](AdminTicketsApi.md#adminticketssummaryget) | **GET** /admin/tickets/summary |  |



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


## adminTicketsIdRequesterGet

> adminTicketsIdRequesterGet(id)



### Example

```ts
import {
  Configuration,
  AdminTicketsApi,
} from '';
import type { AdminTicketsIdRequesterGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminTicketsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AdminTicketsIdRequesterGetRequest;

  try {
    const data = await api.adminTicketsIdRequesterGet(body);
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


## adminTicketsIdRequesterHistoryGet

> adminTicketsIdRequesterHistoryGet(id, limit)



### Example

```ts
import {
  Configuration,
  AdminTicketsApi,
} from '';
import type { AdminTicketsIdRequesterHistoryGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminTicketsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    limit: 56,
  } satisfies AdminTicketsIdRequesterHistoryGetRequest;

  try {
    const data = await api.adminTicketsIdRequesterHistoryGet(body);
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
| **limit** | `number` |  | [Optional] [Defaults to `5`] |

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


## adminTicketsIdRequesterPhoneGet

> adminTicketsIdRequesterPhoneGet(id)



### Example

```ts
import {
  Configuration,
  AdminTicketsApi,
} from '';
import type { AdminTicketsIdRequesterPhoneGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminTicketsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AdminTicketsIdRequesterPhoneGetRequest;

  try {
    const data = await api.adminTicketsIdRequesterPhoneGet(body);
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


## adminTicketsPageGet

> adminTicketsPageGet(status, category, keyword, page, pageSize)



### Example

```ts
import {
  Configuration,
  AdminTicketsApi,
} from '';
import type { AdminTicketsPageGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminTicketsApi();

  const body = {
    // number (optional)
    status: 56,
    // number (optional)
    category: 56,
    // string (optional)
    keyword: keyword_example,
    // number (optional)
    page: 56,
    // number (optional)
    pageSize: 56,
  } satisfies AdminTicketsPageGetRequest;

  try {
    const data = await api.adminTicketsPageGet(body);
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
| **category** | `number` |  | [Optional] [Defaults to `undefined`] |
| **keyword** | `string` |  | [Optional] [Defaults to `undefined`] |
| **page** | `number` |  | [Optional] [Defaults to `1`] |
| **pageSize** | `number` |  | [Optional] [Defaults to `20`] |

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


## adminTicketsSummaryGet

> adminTicketsSummaryGet(category, keyword)



### Example

```ts
import {
  Configuration,
  AdminTicketsApi,
} from '';
import type { AdminTicketsSummaryGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminTicketsApi();

  const body = {
    // number (optional)
    category: 56,
    // string (optional)
    keyword: keyword_example,
  } satisfies AdminTicketsSummaryGetRequest;

  try {
    const data = await api.adminTicketsSummaryGet(body);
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
| **category** | `number` |  | [Optional] [Defaults to `undefined`] |
| **keyword** | `string` |  | [Optional] [Defaults to `undefined`] |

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

