# AdminAnnouncementsApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**adminAnnouncementsGet**](AdminAnnouncementsApi.md#adminannouncementsget) | **GET** /admin/announcements |  |
| [**adminAnnouncementsIdDelete**](AdminAnnouncementsApi.md#adminannouncementsiddelete) | **DELETE** /admin/announcements/{id} |  |
| [**adminAnnouncementsIdPublishedPut**](AdminAnnouncementsApi.md#adminannouncementsidpublishedput) | **PUT** /admin/announcements/{id}/published |  |
| [**adminAnnouncementsIdPut**](AdminAnnouncementsApi.md#adminannouncementsidput) | **PUT** /admin/announcements/{id} |  |
| [**adminAnnouncementsPost**](AdminAnnouncementsApi.md#adminannouncementspost) | **POST** /admin/announcements |  |



## adminAnnouncementsGet

> adminAnnouncementsGet()



### Example

```ts
import {
  Configuration,
  AdminAnnouncementsApi,
} from '';
import type { AdminAnnouncementsGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminAnnouncementsApi();

  try {
    const data = await api.adminAnnouncementsGet();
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


## adminAnnouncementsIdDelete

> adminAnnouncementsIdDelete(id)



### Example

```ts
import {
  Configuration,
  AdminAnnouncementsApi,
} from '';
import type { AdminAnnouncementsIdDeleteRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminAnnouncementsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AdminAnnouncementsIdDeleteRequest;

  try {
    const data = await api.adminAnnouncementsIdDelete(body);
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


## adminAnnouncementsIdPublishedPut

> adminAnnouncementsIdPublishedPut(id, published)



### Example

```ts
import {
  Configuration,
  AdminAnnouncementsApi,
} from '';
import type { AdminAnnouncementsIdPublishedPutRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminAnnouncementsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // boolean (optional)
    published: true,
  } satisfies AdminAnnouncementsIdPublishedPutRequest;

  try {
    const data = await api.adminAnnouncementsIdPublishedPut(body);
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
| **published** | `boolean` |  | [Optional] [Defaults to `undefined`] |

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


## adminAnnouncementsIdPut

> adminAnnouncementsIdPut(id, announcementRequest)



### Example

```ts
import {
  Configuration,
  AdminAnnouncementsApi,
} from '';
import type { AdminAnnouncementsIdPutRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminAnnouncementsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // AnnouncementRequest
    announcementRequest: ...,
  } satisfies AdminAnnouncementsIdPutRequest;

  try {
    const data = await api.adminAnnouncementsIdPut(body);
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
| **announcementRequest** | [AnnouncementRequest](AnnouncementRequest.md) |  | |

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


## adminAnnouncementsPost

> adminAnnouncementsPost(announcementRequest)



### Example

```ts
import {
  Configuration,
  AdminAnnouncementsApi,
} from '';
import type { AdminAnnouncementsPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminAnnouncementsApi();

  const body = {
    // AnnouncementRequest
    announcementRequest: ...,
  } satisfies AdminAnnouncementsPostRequest;

  try {
    const data = await api.adminAnnouncementsPost(body);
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
| **announcementRequest** | [AnnouncementRequest](AnnouncementRequest.md) |  | |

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

