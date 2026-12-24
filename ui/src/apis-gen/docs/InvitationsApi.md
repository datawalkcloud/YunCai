# InvitationsApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**accountsetsAccountSetIdInvitationsGet**](InvitationsApi.md#accountsetsaccountsetidinvitationsget) | **GET** /accountsets/{accountSetId}/invitations |  |
| [**accountsetsAccountSetIdInvitationsIdDelete**](InvitationsApi.md#accountsetsaccountsetidinvitationsiddelete) | **DELETE** /accountsets/{accountSetId}/invitations/{id} |  |
| [**accountsetsAccountSetIdInvitationsPost**](InvitationsApi.md#accountsetsaccountsetidinvitationspost) | **POST** /accountsets/{accountSetId}/invitations |  |
| [**invitationsAcceptPost**](InvitationsApi.md#invitationsacceptpost) | **POST** /invitations/accept |  |



## accountsetsAccountSetIdInvitationsGet

> Array&lt;AccountSetInvitationDto&gt; accountsetsAccountSetIdInvitationsGet(accountSetId, pendingOnly)



### Example

```ts
import {
  Configuration,
  InvitationsApi,
} from '';
import type { AccountsetsAccountSetIdInvitationsGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new InvitationsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // boolean (optional)
    pendingOnly: true,
  } satisfies AccountsetsAccountSetIdInvitationsGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdInvitationsGet(body);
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
| **pendingOnly** | `boolean` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**Array&lt;AccountSetInvitationDto&gt;**](AccountSetInvitationDto.md)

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


## accountsetsAccountSetIdInvitationsIdDelete

> accountsetsAccountSetIdInvitationsIdDelete(accountSetId, id)



### Example

```ts
import {
  Configuration,
  InvitationsApi,
} from '';
import type { AccountsetsAccountSetIdInvitationsIdDeleteRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new InvitationsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string
    id: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdInvitationsIdDeleteRequest;

  try {
    const data = await api.accountsetsAccountSetIdInvitationsIdDelete(body);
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


## accountsetsAccountSetIdInvitationsPost

> AccountSetInvitationDto accountsetsAccountSetIdInvitationsPost(accountSetId, createInvitationRequest)



### Example

```ts
import {
  Configuration,
  InvitationsApi,
} from '';
import type { AccountsetsAccountSetIdInvitationsPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new InvitationsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // CreateInvitationRequest
    createInvitationRequest: ...,
  } satisfies AccountsetsAccountSetIdInvitationsPostRequest;

  try {
    const data = await api.accountsetsAccountSetIdInvitationsPost(body);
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
| **createInvitationRequest** | [CreateInvitationRequest](CreateInvitationRequest.md) |  | |

### Return type

[**AccountSetInvitationDto**](AccountSetInvitationDto.md)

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


## invitationsAcceptPost

> invitationsAcceptPost(acceptInvitationRequest)



### Example

```ts
import {
  Configuration,
  InvitationsApi,
} from '';
import type { InvitationsAcceptPostRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new InvitationsApi();

  const body = {
    // AcceptInvitationRequest
    acceptInvitationRequest: ...,
  } satisfies InvitationsAcceptPostRequest;

  try {
    const data = await api.invitationsAcceptPost(body);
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
| **acceptInvitationRequest** | [AcceptInvitationRequest](AcceptInvitationRequest.md) |  | |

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

