# SettlementApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**accountsetsAccountSetIdSettlementsCounterpartiesGet**](SettlementApi.md#accountsetsaccountsetidsettlementscounterpartiesget) | **GET** /accountsets/{accountSetId}/settlements/counterparties |  |
| [**accountsetsAccountSetIdSettlementsGet**](SettlementApi.md#accountsetsaccountsetidsettlementsget) | **GET** /accountsets/{accountSetId}/settlements |  |
| [**accountsetsAccountSetIdSettlementsOutstandingGet**](SettlementApi.md#accountsetsaccountsetidsettlementsoutstandingget) | **GET** /accountsets/{accountSetId}/settlements/outstanding |  |
| [**accountsetsAccountSetIdSettlementsPost**](SettlementApi.md#accountsetsaccountsetidsettlementspost) | **POST** /accountsets/{accountSetId}/settlements |  |
| [**accountsetsAccountSetIdSettlementsSettlementIdDelete**](SettlementApi.md#accountsetsaccountsetidsettlementssettlementiddelete) | **DELETE** /accountsets/{accountSetId}/settlements/{settlementId} |  |



## accountsetsAccountSetIdSettlementsCounterpartiesGet

> Array&lt;CounterpartyDto&gt; accountsetsAccountSetIdSettlementsCounterpartiesGet(accountSetId, assistType)



### Example

```ts
import {
  Configuration,
  SettlementApi,
} from '';
import type { AccountsetsAccountSetIdSettlementsCounterpartiesGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new SettlementApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    assistType: 56,
  } satisfies AccountsetsAccountSetIdSettlementsCounterpartiesGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdSettlementsCounterpartiesGet(body);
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
| **assistType** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**Array&lt;CounterpartyDto&gt;**](CounterpartyDto.md)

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


## accountsetsAccountSetIdSettlementsGet

> Array&lt;SettlementRecordDto&gt; accountsetsAccountSetIdSettlementsGet(accountSetId)



### Example

```ts
import {
  Configuration,
  SettlementApi,
} from '';
import type { AccountsetsAccountSetIdSettlementsGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new SettlementApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdSettlementsGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdSettlementsGet(body);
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

[**Array&lt;SettlementRecordDto&gt;**](SettlementRecordDto.md)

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


## accountsetsAccountSetIdSettlementsOutstandingGet

> OutstandingListDto accountsetsAccountSetIdSettlementsOutstandingGet(accountSetId, assistType, assistItemId)



### Example

```ts
import {
  Configuration,
  SettlementApi,
} from '';
import type { AccountsetsAccountSetIdSettlementsOutstandingGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new SettlementApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    assistType: 56,
    // string (optional)
    assistItemId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdSettlementsOutstandingGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdSettlementsOutstandingGet(body);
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
| **assistType** | `number` |  | [Optional] [Defaults to `undefined`] |
| **assistItemId** | `string` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**OutstandingListDto**](OutstandingListDto.md)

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


## accountsetsAccountSetIdSettlementsPost

> SettlementRecordDto accountsetsAccountSetIdSettlementsPost(accountSetId, saveSettlementRequest)



### Example

```ts
import {
  Configuration,
  SettlementApi,
} from '';
import type { AccountsetsAccountSetIdSettlementsPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new SettlementApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // SaveSettlementRequest
    saveSettlementRequest: ...,
  } satisfies AccountsetsAccountSetIdSettlementsPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdSettlementsPost(body);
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
| **saveSettlementRequest** | [SaveSettlementRequest](SaveSettlementRequest.md) |  | |

### Return type

[**SettlementRecordDto**](SettlementRecordDto.md)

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


## accountsetsAccountSetIdSettlementsSettlementIdDelete

> accountsetsAccountSetIdSettlementsSettlementIdDelete(accountSetId, settlementId)



### Example

```ts
import {
  Configuration,
  SettlementApi,
} from '';
import type { AccountsetsAccountSetIdSettlementsSettlementIdDeleteRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new SettlementApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    settlementId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdSettlementsSettlementIdDeleteRequest;

  try {
    const data = await api.accountsetsAccountSetIdSettlementsSettlementIdDelete(body);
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
| **settlementId** | `string` |  | [Defaults to `undefined`] |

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

