# ContactApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**contactPost**](ContactApi.md#contactpost) | **POST** /contact |  |
| [**contactStatusGet**](ContactApi.md#contactstatusget) | **GET** /contact/status |  |



## contactPost

> contactPost(contactRequest)



### Example

```ts
import {
  Configuration,
  ContactApi,
} from '';
import type { ContactPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ContactApi();

  const body = {
    // ContactRequest
    contactRequest: ...,
  } satisfies ContactPostRequest;

  try {
    const data = await api.contactPost(body);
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
| **contactRequest** | [ContactRequest](ContactRequest.md) |  | |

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


## contactStatusGet

> contactStatusGet()



### Example

```ts
import {
  Configuration,
  ContactApi,
} from '';
import type { ContactStatusGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ContactApi();

  try {
    const data = await api.contactStatusGet();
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

