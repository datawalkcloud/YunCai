# TaxExtensionApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**taxExtensionAccountSetIdSessionTicketPost**](TaxExtensionApi.md#taxextensionaccountsetidsessionticketpost) | **POST** /TaxExtension/{accountSetId}/session/ticket |  |
| [**taxExtensionAccountSetIdTasksPost**](TaxExtensionApi.md#taxextensionaccountsetidtaskspost) | **POST** /TaxExtension/{accountSetId}/tasks |  |
| [**taxExtensionAccountSetIdTasksTaskIdStatusGet**](TaxExtensionApi.md#taxextensionaccountsetidtaskstaskidstatusget) | **GET** /TaxExtension/{accountSetId}/tasks/{taskId}/status |  |
| [**taxExtensionPluginHeartbeatPost**](TaxExtensionApi.md#taxextensionpluginheartbeatpost) | **POST** /TaxExtension/plugin/heartbeat |  |
| [**taxExtensionSessionExchangePost**](TaxExtensionApi.md#taxextensionsessionexchangepost) | **POST** /TaxExtension/session/exchange |  |
| [**taxExtensionTasksPollPost**](TaxExtensionApi.md#taxextensiontaskspollpost) | **POST** /TaxExtension/tasks/poll |  |
| [**taxExtensionTasksTaskIdProgressPost**](TaxExtensionApi.md#taxextensiontaskstaskidprogresspost) | **POST** /TaxExtension/tasks/{taskId}/progress |  |
| [**taxExtensionTasksTaskIdResultPost**](TaxExtensionApi.md#taxextensiontaskstaskidresultpost) | **POST** /TaxExtension/tasks/{taskId}/result |  |



## taxExtensionAccountSetIdSessionTicketPost

> TaxExtensionTicketDto taxExtensionAccountSetIdSessionTicketPost(accountSetId, taxExtensionTicketRequest)



### Example

```ts
import {
  Configuration,
  TaxExtensionApi,
} from '';
import type { TaxExtensionAccountSetIdSessionTicketPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TaxExtensionApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // TaxExtensionTicketRequest
    taxExtensionTicketRequest: ...,
  } satisfies TaxExtensionAccountSetIdSessionTicketPostRequest;

  try {
    const data = await api.taxExtensionAccountSetIdSessionTicketPost(body);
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
| **taxExtensionTicketRequest** | [TaxExtensionTicketRequest](TaxExtensionTicketRequest.md) |  | |

### Return type

[**TaxExtensionTicketDto**](TaxExtensionTicketDto.md)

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


## taxExtensionAccountSetIdTasksPost

> TaxExtensionTaskStatusDto taxExtensionAccountSetIdTasksPost(accountSetId, taxExtensionCreateTaskRequest)



### Example

```ts
import {
  Configuration,
  TaxExtensionApi,
} from '';
import type { TaxExtensionAccountSetIdTasksPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TaxExtensionApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // TaxExtensionCreateTaskRequest
    taxExtensionCreateTaskRequest: ...,
  } satisfies TaxExtensionAccountSetIdTasksPostRequest;

  try {
    const data = await api.taxExtensionAccountSetIdTasksPost(body);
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
| **taxExtensionCreateTaskRequest** | [TaxExtensionCreateTaskRequest](TaxExtensionCreateTaskRequest.md) |  | |

### Return type

[**TaxExtensionTaskStatusDto**](TaxExtensionTaskStatusDto.md)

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


## taxExtensionAccountSetIdTasksTaskIdStatusGet

> TaxExtensionTaskStatusDto taxExtensionAccountSetIdTasksTaskIdStatusGet(accountSetId, taskId)



### Example

```ts
import {
  Configuration,
  TaxExtensionApi,
} from '';
import type { TaxExtensionAccountSetIdTasksTaskIdStatusGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TaxExtensionApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    taskId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies TaxExtensionAccountSetIdTasksTaskIdStatusGetRequest;

  try {
    const data = await api.taxExtensionAccountSetIdTasksTaskIdStatusGet(body);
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
| **taskId** | `string` |  | [Defaults to `undefined`] |

### Return type

[**TaxExtensionTaskStatusDto**](TaxExtensionTaskStatusDto.md)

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


## taxExtensionPluginHeartbeatPost

> TaxExtensionHeartbeatDto taxExtensionPluginHeartbeatPost(taxExtensionHeartbeatRequest)



### Example

```ts
import {
  Configuration,
  TaxExtensionApi,
} from '';
import type { TaxExtensionPluginHeartbeatPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TaxExtensionApi();

  const body = {
    // TaxExtensionHeartbeatRequest
    taxExtensionHeartbeatRequest: ...,
  } satisfies TaxExtensionPluginHeartbeatPostRequest;

  try {
    const data = await api.taxExtensionPluginHeartbeatPost(body);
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
| **taxExtensionHeartbeatRequest** | [TaxExtensionHeartbeatRequest](TaxExtensionHeartbeatRequest.md) |  | |

### Return type

[**TaxExtensionHeartbeatDto**](TaxExtensionHeartbeatDto.md)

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


## taxExtensionSessionExchangePost

> TaxExtensionTokenDto taxExtensionSessionExchangePost(taxExtensionExchangeRequest)



### Example

```ts
import {
  Configuration,
  TaxExtensionApi,
} from '';
import type { TaxExtensionSessionExchangePostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TaxExtensionApi();

  const body = {
    // TaxExtensionExchangeRequest
    taxExtensionExchangeRequest: ...,
  } satisfies TaxExtensionSessionExchangePostRequest;

  try {
    const data = await api.taxExtensionSessionExchangePost(body);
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
| **taxExtensionExchangeRequest** | [TaxExtensionExchangeRequest](TaxExtensionExchangeRequest.md) |  | |

### Return type

[**TaxExtensionTokenDto**](TaxExtensionTokenDto.md)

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


## taxExtensionTasksPollPost

> Array&lt;TaxExtensionTaskDto&gt; taxExtensionTasksPollPost(taxExtensionPollRequest)



### Example

```ts
import {
  Configuration,
  TaxExtensionApi,
} from '';
import type { TaxExtensionTasksPollPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TaxExtensionApi();

  const body = {
    // TaxExtensionPollRequest
    taxExtensionPollRequest: ...,
  } satisfies TaxExtensionTasksPollPostRequest;

  try {
    const data = await api.taxExtensionTasksPollPost(body);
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
| **taxExtensionPollRequest** | [TaxExtensionPollRequest](TaxExtensionPollRequest.md) |  | |

### Return type

[**Array&lt;TaxExtensionTaskDto&gt;**](TaxExtensionTaskDto.md)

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


## taxExtensionTasksTaskIdProgressPost

> taxExtensionTasksTaskIdProgressPost(taskId, taxExtensionProgressRequest)



### Example

```ts
import {
  Configuration,
  TaxExtensionApi,
} from '';
import type { TaxExtensionTasksTaskIdProgressPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TaxExtensionApi();

  const body = {
    // string
    taskId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // TaxExtensionProgressRequest
    taxExtensionProgressRequest: ...,
  } satisfies TaxExtensionTasksTaskIdProgressPostRequest;

  try {
    const data = await api.taxExtensionTasksTaskIdProgressPost(body);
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
| **taskId** | `string` |  | [Defaults to `undefined`] |
| **taxExtensionProgressRequest** | [TaxExtensionProgressRequest](TaxExtensionProgressRequest.md) |  | |

### Return type

`void` (Empty response body)

### Authorization

No authorization required

### HTTP request headers

- **Content-Type**: `application/json`, `text/json`, `application/*+json`
- **Accept**: Not defined


### HTTP response details
| Status code | Description | Response headers |
|-------------|-------------|------------------|
| **200** | OK |  -  |

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


## taxExtensionTasksTaskIdResultPost

> TaxExtensionAckDto taxExtensionTasksTaskIdResultPost(taskId, taxExtensionResultRequest)



### Example

```ts
import {
  Configuration,
  TaxExtensionApi,
} from '';
import type { TaxExtensionTasksTaskIdResultPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new TaxExtensionApi();

  const body = {
    // string
    taskId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // TaxExtensionResultRequest
    taxExtensionResultRequest: ...,
  } satisfies TaxExtensionTasksTaskIdResultPostRequest;

  try {
    const data = await api.taxExtensionTasksTaskIdResultPost(body);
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
| **taskId** | `string` |  | [Defaults to `undefined`] |
| **taxExtensionResultRequest** | [TaxExtensionResultRequest](TaxExtensionResultRequest.md) |  | |

### Return type

[**TaxExtensionAckDto**](TaxExtensionAckDto.md)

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

