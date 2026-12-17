# TicketsApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**ticketsGet**](TicketsApi.md#ticketsget) | **GET** /tickets |  |
| [**ticketsIdAttachmentsAttachmentIdGet**](TicketsApi.md#ticketsidattachmentsattachmentidget) | **GET** /tickets/{id}/attachments/{attachmentId} |  |
| [**ticketsIdGet**](TicketsApi.md#ticketsidget) | **GET** /tickets/{id} |  |
| [**ticketsIdMessagesPost**](TicketsApi.md#ticketsidmessagespost) | **POST** /tickets/{id}/messages |  |
| [**ticketsPost**](TicketsApi.md#ticketspost) | **POST** /tickets |  |
| [**ticketsSummaryGet**](TicketsApi.md#ticketssummaryget) | **GET** /tickets/summary |  |



## ticketsGet

> ticketsGet()



### Example

```ts
import {
  Configuration,
  TicketsApi,
} from '';
import type { TicketsGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TicketsApi();

  try {
    const data = await api.ticketsGet();
    console.log(data);
  } catch (error) {
    console.error(error);
  }
}

// Run the test
example().catch(console.error);
```

### Parameters

This endpoint does not need any parameter.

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


## ticketsIdAttachmentsAttachmentIdGet

> ticketsIdAttachmentsAttachmentIdGet(id, attachmentId)



### Example

```ts
import {
  Configuration,
  TicketsApi,
} from '';
import type { TicketsIdAttachmentsAttachmentIdGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TicketsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    attachmentId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies TicketsIdAttachmentsAttachmentIdGetRequest;

  try {
    const data = await api.ticketsIdAttachmentsAttachmentIdGet(body);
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


## ticketsIdGet

> ticketsIdGet(id)



### Example

```ts
import {
  Configuration,
  TicketsApi,
} from '';
import type { TicketsIdGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TicketsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies TicketsIdGetRequest;

  try {
    const data = await api.ticketsIdGet(body);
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


## ticketsIdMessagesPost

> ticketsIdMessagesPost(id)



### Example

```ts
import {
  Configuration,
  TicketsApi,
} from '';
import type { TicketsIdMessagesPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TicketsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies TicketsIdMessagesPostRequest;

  try {
    const data = await api.ticketsIdMessagesPost(body);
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


## ticketsPost

> ticketsPost()



### Example

```ts
import {
  Configuration,
  TicketsApi,
} from '';
import type { TicketsPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TicketsApi();

  try {
    const data = await api.ticketsPost();
    console.log(data);
  } catch (error) {
    console.error(error);
  }
}

// Run the test
example().catch(console.error);
```

### Parameters

This endpoint does not need any parameter.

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


## ticketsSummaryGet

> ticketsSummaryGet()



### Example

```ts
import {
  Configuration,
  TicketsApi,
} from '';
import type { TicketsSummaryGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TicketsApi();

  try {
    const data = await api.ticketsSummaryGet();
    console.log(data);
  } catch (error) {
    console.error(error);
  }
}

// Run the test
example().catch(console.error);
```

### Parameters

This endpoint does not need any parameter.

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

