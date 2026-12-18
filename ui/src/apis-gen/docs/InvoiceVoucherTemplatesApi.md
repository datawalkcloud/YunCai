# InvoiceVoucherTemplatesApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**accountsetsAccountSetIdInvoiceVoucherTemplatesGet**](InvoiceVoucherTemplatesApi.md#accountsetsaccountsetidinvoicevouchertemplatesget) | **GET** /accountsets/{accountSetId}/invoice-voucher-templates |  |
| [**accountsetsAccountSetIdInvoiceVoucherTemplatesIdDelete**](InvoiceVoucherTemplatesApi.md#accountsetsaccountsetidinvoicevouchertemplatesiddelete) | **DELETE** /accountsets/{accountSetId}/invoice-voucher-templates/{id} |  |
| [**accountsetsAccountSetIdInvoiceVoucherTemplatesIdEnabledPatch**](InvoiceVoucherTemplatesApi.md#accountsetsaccountsetidinvoicevouchertemplatesidenabledpatch) | **PATCH** /accountsets/{accountSetId}/invoice-voucher-templates/{id}/enabled |  |
| [**accountsetsAccountSetIdInvoiceVoucherTemplatesIdPut**](InvoiceVoucherTemplatesApi.md#accountsetsaccountsetidinvoicevouchertemplatesidput) | **PUT** /accountsets/{accountSetId}/invoice-voucher-templates/{id} |  |
| [**accountsetsAccountSetIdInvoiceVoucherTemplatesPost**](InvoiceVoucherTemplatesApi.md#accountsetsaccountsetidinvoicevouchertemplatespost) | **POST** /accountsets/{accountSetId}/invoice-voucher-templates |  |



## accountsetsAccountSetIdInvoiceVoucherTemplatesGet

> Array&lt;InvoiceVoucherTemplateDto&gt; accountsetsAccountSetIdInvoiceVoucherTemplatesGet(accountSetId)



### Example

```ts
import {
  Configuration,
  InvoiceVoucherTemplatesApi,
} from '';
import type { AccountsetsAccountSetIdInvoiceVoucherTemplatesGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new InvoiceVoucherTemplatesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdInvoiceVoucherTemplatesGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdInvoiceVoucherTemplatesGet(body);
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

[**Array&lt;InvoiceVoucherTemplateDto&gt;**](InvoiceVoucherTemplateDto.md)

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


## accountsetsAccountSetIdInvoiceVoucherTemplatesIdDelete

> accountsetsAccountSetIdInvoiceVoucherTemplatesIdDelete(accountSetId, id)



### Example

```ts
import {
  Configuration,
  InvoiceVoucherTemplatesApi,
} from '';
import type { AccountsetsAccountSetIdInvoiceVoucherTemplatesIdDeleteRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new InvoiceVoucherTemplatesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdInvoiceVoucherTemplatesIdDeleteRequest;

  try {
    const data = await api.accountsetsAccountSetIdInvoiceVoucherTemplatesIdDelete(body);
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


## accountsetsAccountSetIdInvoiceVoucherTemplatesIdEnabledPatch

> InvoiceVoucherTemplateDto accountsetsAccountSetIdInvoiceVoucherTemplatesIdEnabledPatch(accountSetId, id, setInvoiceVoucherTemplateEnabledRequest)



### Example

```ts
import {
  Configuration,
  InvoiceVoucherTemplatesApi,
} from '';
import type { AccountsetsAccountSetIdInvoiceVoucherTemplatesIdEnabledPatchRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new InvoiceVoucherTemplatesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // SetInvoiceVoucherTemplateEnabledRequest
    setInvoiceVoucherTemplateEnabledRequest: ...,
  } satisfies AccountsetsAccountSetIdInvoiceVoucherTemplatesIdEnabledPatchRequest;

  try {
    const data = await api.accountsetsAccountSetIdInvoiceVoucherTemplatesIdEnabledPatch(body);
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
| **setInvoiceVoucherTemplateEnabledRequest** | [SetInvoiceVoucherTemplateEnabledRequest](SetInvoiceVoucherTemplateEnabledRequest.md) |  | |

### Return type

[**InvoiceVoucherTemplateDto**](InvoiceVoucherTemplateDto.md)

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


## accountsetsAccountSetIdInvoiceVoucherTemplatesIdPut

> InvoiceVoucherTemplateDto accountsetsAccountSetIdInvoiceVoucherTemplatesIdPut(accountSetId, id, updateInvoiceVoucherTemplateRequest)



### Example

```ts
import {
  Configuration,
  InvoiceVoucherTemplatesApi,
} from '';
import type { AccountsetsAccountSetIdInvoiceVoucherTemplatesIdPutRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new InvoiceVoucherTemplatesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // UpdateInvoiceVoucherTemplateRequest
    updateInvoiceVoucherTemplateRequest: ...,
  } satisfies AccountsetsAccountSetIdInvoiceVoucherTemplatesIdPutRequest;

  try {
    const data = await api.accountsetsAccountSetIdInvoiceVoucherTemplatesIdPut(body);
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
| **updateInvoiceVoucherTemplateRequest** | [UpdateInvoiceVoucherTemplateRequest](UpdateInvoiceVoucherTemplateRequest.md) |  | |

### Return type

[**InvoiceVoucherTemplateDto**](InvoiceVoucherTemplateDto.md)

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


## accountsetsAccountSetIdInvoiceVoucherTemplatesPost

> InvoiceVoucherTemplateDto accountsetsAccountSetIdInvoiceVoucherTemplatesPost(accountSetId, createInvoiceVoucherTemplateRequest)



### Example

```ts
import {
  Configuration,
  InvoiceVoucherTemplatesApi,
} from '';
import type { AccountsetsAccountSetIdInvoiceVoucherTemplatesPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new InvoiceVoucherTemplatesApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // CreateInvoiceVoucherTemplateRequest
    createInvoiceVoucherTemplateRequest: ...,
  } satisfies AccountsetsAccountSetIdInvoiceVoucherTemplatesPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdInvoiceVoucherTemplatesPost(body);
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
| **createInvoiceVoucherTemplateRequest** | [CreateInvoiceVoucherTemplateRequest](CreateInvoiceVoucherTemplateRequest.md) |  | |

### Return type

[**InvoiceVoucherTemplateDto**](InvoiceVoucherTemplateDto.md)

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

