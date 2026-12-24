# CurrencyRatesApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**accountsetsAccountSetIdCurrencyRatesFetchPost**](CurrencyRatesApi.md#accountsetsaccountsetidcurrencyratesfetchpost) | **POST** /accountsets/{accountSetId}/currency-rates/fetch |  |
| [**accountsetsAccountSetIdCurrencyRatesGet**](CurrencyRatesApi.md#accountsetsaccountsetidcurrencyratesget) | **GET** /accountsets/{accountSetId}/currency-rates |  |
| [**accountsetsAccountSetIdCurrencyRatesIdDelete**](CurrencyRatesApi.md#accountsetsaccountsetidcurrencyratesiddelete) | **DELETE** /accountsets/{accountSetId}/currency-rates/{id} |  |
| [**accountsetsAccountSetIdCurrencyRatesPost**](CurrencyRatesApi.md#accountsetsaccountsetidcurrencyratespost) | **POST** /accountsets/{accountSetId}/currency-rates |  |
| [**accountsetsAccountSetIdCurrencyRatesResolveGet**](CurrencyRatesApi.md#accountsetsaccountsetidcurrencyratesresolveget) | **GET** /accountsets/{accountSetId}/currency-rates/resolve |  |



## accountsetsAccountSetIdCurrencyRatesFetchPost

> FetchRatesResult accountsetsAccountSetIdCurrencyRatesFetchPost(accountSetId, period)



### Example

```ts
import {
  Configuration,
  CurrencyRatesApi,
} from '';
import type { AccountsetsAccountSetIdCurrencyRatesFetchPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new CurrencyRatesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    period: 56,
  } satisfies AccountsetsAccountSetIdCurrencyRatesFetchPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdCurrencyRatesFetchPost(body);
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
| **period** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**FetchRatesResult**](FetchRatesResult.md)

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


## accountsetsAccountSetIdCurrencyRatesGet

> Array&lt;CurrencyRateDto&gt; accountsetsAccountSetIdCurrencyRatesGet(accountSetId)



### Example

```ts
import {
  Configuration,
  CurrencyRatesApi,
} from '';
import type { AccountsetsAccountSetIdCurrencyRatesGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new CurrencyRatesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdCurrencyRatesGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdCurrencyRatesGet(body);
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

[**Array&lt;CurrencyRateDto&gt;**](CurrencyRateDto.md)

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


## accountsetsAccountSetIdCurrencyRatesIdDelete

> accountsetsAccountSetIdCurrencyRatesIdDelete(accountSetId, id)



### Example

```ts
import {
  Configuration,
  CurrencyRatesApi,
} from '';
import type { AccountsetsAccountSetIdCurrencyRatesIdDeleteRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new CurrencyRatesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdCurrencyRatesIdDeleteRequest;

  try {
    const data = await api.accountsetsAccountSetIdCurrencyRatesIdDelete(body);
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


## accountsetsAccountSetIdCurrencyRatesPost

> CurrencyRateDto accountsetsAccountSetIdCurrencyRatesPost(accountSetId, saveCurrencyRateRequest)



### Example

```ts
import {
  Configuration,
  CurrencyRatesApi,
} from '';
import type { AccountsetsAccountSetIdCurrencyRatesPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new CurrencyRatesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // SaveCurrencyRateRequest
    saveCurrencyRateRequest: ...,
  } satisfies AccountsetsAccountSetIdCurrencyRatesPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdCurrencyRatesPost(body);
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
| **saveCurrencyRateRequest** | [SaveCurrencyRateRequest](SaveCurrencyRateRequest.md) |  | |

### Return type

[**CurrencyRateDto**](CurrencyRateDto.md)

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


## accountsetsAccountSetIdCurrencyRatesResolveGet

> accountsetsAccountSetIdCurrencyRatesResolveGet(accountSetId, currencyId, period)



### Example

```ts
import {
  Configuration,
  CurrencyRatesApi,
} from '';
import type { AccountsetsAccountSetIdCurrencyRatesResolveGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new CurrencyRatesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string (optional)
    currencyId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    period: 56,
  } satisfies AccountsetsAccountSetIdCurrencyRatesResolveGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdCurrencyRatesResolveGet(body);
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
| **currencyId** | `string` |  | [Optional] [Defaults to `undefined`] |
| **period** | `number` |  | [Optional] [Defaults to `undefined`] |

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

