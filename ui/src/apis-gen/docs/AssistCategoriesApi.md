# AssistCategoriesApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**accountsetsAccountSetIdAssistCategoriesGet**](AssistCategoriesApi.md#accountsetsaccountsetidassistcategoriesget) | **GET** /accountsets/{accountSetId}/assist-categories |  |
| [**accountsetsAccountSetIdAssistCategoriesPost**](AssistCategoriesApi.md#accountsetsaccountsetidassistcategoriespost) | **POST** /accountsets/{accountSetId}/assist-categories |  |
| [**accountsetsAccountSetIdAssistCategoriesTypeColumnsPut**](AssistCategoriesApi.md#accountsetsaccountsetidassistcategoriestypecolumnsput) | **PUT** /accountsets/{accountSetId}/assist-categories/{type}/columns |  |
| [**accountsetsAccountSetIdAssistCategoriesTypeDelete**](AssistCategoriesApi.md#accountsetsaccountsetidassistcategoriestypedelete) | **DELETE** /accountsets/{accountSetId}/assist-categories/{type} |  |
| [**accountsetsAccountSetIdAssistCategoriesTypePut**](AssistCategoriesApi.md#accountsetsaccountsetidassistcategoriestypeput) | **PUT** /accountsets/{accountSetId}/assist-categories/{type} |  |



## accountsetsAccountSetIdAssistCategoriesGet

> Array&lt;AssistCategoryDto&gt; accountsetsAccountSetIdAssistCategoriesGet(accountSetId)



### Example

```ts
import {
  Configuration,
  AssistCategoriesApi,
} from '';
import type { AccountsetsAccountSetIdAssistCategoriesGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AssistCategoriesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdAssistCategoriesGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdAssistCategoriesGet(body);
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

### Return type

[**Array&lt;AssistCategoryDto&gt;**](AssistCategoryDto.md)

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


## accountsetsAccountSetIdAssistCategoriesPost

> AssistCategoryDto accountsetsAccountSetIdAssistCategoriesPost(accountSetId, createAssistCategoryRequest)



### Example

```ts
import {
  Configuration,
  AssistCategoriesApi,
} from '';
import type { AccountsetsAccountSetIdAssistCategoriesPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AssistCategoriesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // CreateAssistCategoryRequest
    createAssistCategoryRequest: ...,
  } satisfies AccountsetsAccountSetIdAssistCategoriesPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdAssistCategoriesPost(body);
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
| **createAssistCategoryRequest** | [CreateAssistCategoryRequest](CreateAssistCategoryRequest.md) |  | |

### Return type

[**AssistCategoryDto**](AssistCategoryDto.md)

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


## accountsetsAccountSetIdAssistCategoriesTypeColumnsPut

> accountsetsAccountSetIdAssistCategoriesTypeColumnsPut(accountSetId, type, saveAssistColumnsRequest)



### Example

```ts
import {
  Configuration,
  AssistCategoriesApi,
} from '';
import type { AccountsetsAccountSetIdAssistCategoriesTypeColumnsPutRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AssistCategoriesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number
    type: 56,
    // SaveAssistColumnsRequest
    saveAssistColumnsRequest: ...,
  } satisfies AccountsetsAccountSetIdAssistCategoriesTypeColumnsPutRequest;

  try {
    const data = await api.accountsetsAccountSetIdAssistCategoriesTypeColumnsPut(body);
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
| **type** | `number` |  | [Defaults to `undefined`] |
| **saveAssistColumnsRequest** | [SaveAssistColumnsRequest](SaveAssistColumnsRequest.md) |  | |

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


## accountsetsAccountSetIdAssistCategoriesTypeDelete

> accountsetsAccountSetIdAssistCategoriesTypeDelete(accountSetId, type)



### Example

```ts
import {
  Configuration,
  AssistCategoriesApi,
} from '';
import type { AccountsetsAccountSetIdAssistCategoriesTypeDeleteRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AssistCategoriesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number
    type: 56,
  } satisfies AccountsetsAccountSetIdAssistCategoriesTypeDeleteRequest;

  try {
    const data = await api.accountsetsAccountSetIdAssistCategoriesTypeDelete(body);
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
| **type** | `number` |  | [Defaults to `undefined`] |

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


## accountsetsAccountSetIdAssistCategoriesTypePut

> accountsetsAccountSetIdAssistCategoriesTypePut(accountSetId, type, updateAssistCategoryRequest)



### Example

```ts
import {
  Configuration,
  AssistCategoriesApi,
} from '';
import type { AccountsetsAccountSetIdAssistCategoriesTypePutRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AssistCategoriesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number
    type: 56,
    // UpdateAssistCategoryRequest
    updateAssistCategoryRequest: ...,
  } satisfies AccountsetsAccountSetIdAssistCategoriesTypePutRequest;

  try {
    const data = await api.accountsetsAccountSetIdAssistCategoriesTypePut(body);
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
| **type** | `number` |  | [Defaults to `undefined`] |
| **updateAssistCategoryRequest** | [UpdateAssistCategoryRequest](UpdateAssistCategoryRequest.md) |  | |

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

