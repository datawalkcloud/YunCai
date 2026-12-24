# AccountSetPeriodApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**accountsetsAccountSetIdStartPeriodPreviewPost**](AccountSetPeriodApi.md#accountsetsaccountsetidstartperiodpreviewpost) | **POST** /accountsets/{accountSetId}/start-period/preview |  |
| [**accountsetsAccountSetIdStartPeriodPut**](AccountSetPeriodApi.md#accountsetsaccountsetidstartperiodput) | **PUT** /accountsets/{accountSetId}/start-period |  |



## accountsetsAccountSetIdStartPeriodPreviewPost

> StartPeriodPreviewDto accountsetsAccountSetIdStartPeriodPreviewPost(accountSetId, changeStartPeriodRequest)



### Example

```ts
import {
  Configuration,
  AccountSetPeriodApi,
} from '';
import type { AccountsetsAccountSetIdStartPeriodPreviewPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AccountSetPeriodApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // ChangeStartPeriodRequest
    changeStartPeriodRequest: ...,
  } satisfies AccountsetsAccountSetIdStartPeriodPreviewPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdStartPeriodPreviewPost(body);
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
| **changeStartPeriodRequest** | [ChangeStartPeriodRequest](ChangeStartPeriodRequest.md) |  | |

### Return type

[**StartPeriodPreviewDto**](StartPeriodPreviewDto.md)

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


## accountsetsAccountSetIdStartPeriodPut

> AccountSetDto accountsetsAccountSetIdStartPeriodPut(accountSetId, changeStartPeriodRequest)



### Example

```ts
import {
  Configuration,
  AccountSetPeriodApi,
} from '';
import type { AccountsetsAccountSetIdStartPeriodPutRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AccountSetPeriodApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // ChangeStartPeriodRequest
    changeStartPeriodRequest: ...,
  } satisfies AccountsetsAccountSetIdStartPeriodPutRequest;

  try {
    const data = await api.accountsetsAccountSetIdStartPeriodPut(body);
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
| **changeStartPeriodRequest** | [ChangeStartPeriodRequest](ChangeStartPeriodRequest.md) |  | |

### Return type

[**AccountSetDto**](AccountSetDto.md)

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

