# AnnouncementsApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**announcementsBannerGet**](AnnouncementsApi.md#announcementsbannerget) | **GET** /announcements/banner |  |
| [**announcementsBellGet**](AnnouncementsApi.md#announcementsbellget) | **GET** /announcements/bell |  |
| [**announcementsIdReadPut**](AnnouncementsApi.md#announcementsidreadput) | **PUT** /announcements/{id}/read |  |
| [**announcementsLoginModalGet**](AnnouncementsApi.md#announcementsloginmodalget) | **GET** /announcements/login-modal |  |



## announcementsBannerGet

> announcementsBannerGet()



### Example

```ts
import {
  Configuration,
  AnnouncementsApi,
} from '';
import type { AnnouncementsBannerGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AnnouncementsApi();

  try {
    const data = await api.announcementsBannerGet();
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


## announcementsBellGet

> announcementsBellGet()



### Example

```ts
import {
  Configuration,
  AnnouncementsApi,
} from '';
import type { AnnouncementsBellGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AnnouncementsApi();

  try {
    const data = await api.announcementsBellGet();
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


## announcementsIdReadPut

> announcementsIdReadPut(id)



### Example

```ts
import {
  Configuration,
  AnnouncementsApi,
} from '';
import type { AnnouncementsIdReadPutRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AnnouncementsApi();

  const body = {
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AnnouncementsIdReadPutRequest;

  try {
    const data = await api.announcementsIdReadPut(body);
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


## announcementsLoginModalGet

> announcementsLoginModalGet()



### Example

```ts
import {
  Configuration,
  AnnouncementsApi,
} from '';
import type { AnnouncementsLoginModalGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AnnouncementsApi();

  try {
    const data = await api.announcementsLoginModalGet();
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

