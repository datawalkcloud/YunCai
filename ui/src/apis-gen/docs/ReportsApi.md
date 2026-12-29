# ReportsApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**accountsetsAccountSetIdReportsBalanceSheetDrilldownGet**](ReportsApi.md#accountsetsaccountsetidreportsbalancesheetdrilldownget) | **GET** /accountsets/{accountSetId}/Reports/balance-sheet/drilldown |  |
| [**accountsetsAccountSetIdReportsBalanceSheetGet**](ReportsApi.md#accountsetsaccountsetidreportsbalancesheetget) | **GET** /accountsets/{accountSetId}/Reports/balance-sheet |  |
| [**accountsetsAccountSetIdReportsBalanceSheetPdfGet**](ReportsApi.md#accountsetsaccountsetidreportsbalancesheetpdfget) | **GET** /accountsets/{accountSetId}/Reports/balance-sheet/pdf |  |
| [**accountsetsAccountSetIdReportsBankJournalExportGet**](ReportsApi.md#accountsetsaccountsetidreportsbankjournalexportget) | **GET** /accountsets/{accountSetId}/Reports/bank-journal/export |  |
| [**accountsetsAccountSetIdReportsBankJournalGet**](ReportsApi.md#accountsetsaccountsetidreportsbankjournalget) | **GET** /accountsets/{accountSetId}/Reports/bank-journal |  |
| [**accountsetsAccountSetIdReportsCashFlowAssistGet**](ReportsApi.md#accountsetsaccountsetidreportscashflowassistget) | **GET** /accountsets/{accountSetId}/Reports/cash-flow-assist |  |
| [**accountsetsAccountSetIdReportsCashFlowFormulaGet**](ReportsApi.md#accountsetsaccountsetidreportscashflowformulaget) | **GET** /accountsets/{accountSetId}/Reports/cash-flow-formula |  |
| [**accountsetsAccountSetIdReportsCashFlowFormulasGet**](ReportsApi.md#accountsetsaccountsetidreportscashflowformulasget) | **GET** /accountsets/{accountSetId}/Reports/cash-flow-formulas |  |
| [**accountsetsAccountSetIdReportsCashFlowFormulasPut**](ReportsApi.md#accountsetsaccountsetidreportscashflowformulasput) | **PUT** /accountsets/{accountSetId}/Reports/cash-flow-formulas |  |
| [**accountsetsAccountSetIdReportsCashFlowGet**](ReportsApi.md#accountsetsaccountsetidreportscashflowget) | **GET** /accountsets/{accountSetId}/Reports/cash-flow |  |
| [**accountsetsAccountSetIdReportsCashFlowOpeningGet**](ReportsApi.md#accountsetsaccountsetidreportscashflowopeningget) | **GET** /accountsets/{accountSetId}/Reports/cash-flow-opening |  |
| [**accountsetsAccountSetIdReportsCashFlowQuarterGet**](ReportsApi.md#accountsetsaccountsetidreportscashflowquarterget) | **GET** /accountsets/{accountSetId}/Reports/cash-flow-quarter |  |
| [**accountsetsAccountSetIdReportsCashFlowSupplementGet**](ReportsApi.md#accountsetsaccountsetidreportscashflowsupplementget) | **GET** /accountsets/{accountSetId}/Reports/cash-flow-supplement |  |
| [**accountsetsAccountSetIdReportsCashFlowWorkpaperGet**](ReportsApi.md#accountsetsaccountsetidreportscashflowworkpaperget) | **GET** /accountsets/{accountSetId}/Reports/cash-flow-workpaper |  |
| [**accountsetsAccountSetIdReportsCashJournalExportGet**](ReportsApi.md#accountsetsaccountsetidreportscashjournalexportget) | **GET** /accountsets/{accountSetId}/Reports/cash-journal/export |  |
| [**accountsetsAccountSetIdReportsCashJournalGet**](ReportsApi.md#accountsetsaccountsetidreportscashjournalget) | **GET** /accountsets/{accountSetId}/Reports/cash-journal |  |
| [**accountsetsAccountSetIdReportsDepartmentIncomeGet**](ReportsApi.md#accountsetsaccountsetidreportsdepartmentincomeget) | **GET** /accountsets/{accountSetId}/Reports/department-income |  |
| [**accountsetsAccountSetIdReportsEquityChangeGet**](ReportsApi.md#accountsetsaccountsetidreportsequitychangeget) | **GET** /accountsets/{accountSetId}/Reports/equity-change |  |
| [**accountsetsAccountSetIdReportsExpenseDetailGet**](ReportsApi.md#accountsetsaccountsetidreportsexpensedetailget) | **GET** /accountsets/{accountSetId}/Reports/expense-detail |  |
| [**accountsetsAccountSetIdReportsExportGet**](ReportsApi.md#accountsetsaccountsetidreportsexportget) | **GET** /accountsets/{accountSetId}/Reports/export |  |
| [**accountsetsAccountSetIdReportsFinancialSummaryGet**](ReportsApi.md#accountsetsaccountsetidreportsfinancialsummaryget) | **GET** /accountsets/{accountSetId}/Reports/financial-summary |  |
| [**accountsetsAccountSetIdReportsIncomeQuarterGet**](ReportsApi.md#accountsetsaccountsetidreportsincomequarterget) | **GET** /accountsets/{accountSetId}/Reports/income-quarter |  |
| [**accountsetsAccountSetIdReportsIncomeStatementDrilldownGet**](ReportsApi.md#accountsetsaccountsetidreportsincomestatementdrilldownget) | **GET** /accountsets/{accountSetId}/Reports/income-statement/drilldown |  |
| [**accountsetsAccountSetIdReportsIncomeStatementGet**](ReportsApi.md#accountsetsaccountsetidreportsincomestatementget) | **GET** /accountsets/{accountSetId}/Reports/income-statement |  |
| [**accountsetsAccountSetIdReportsPdfGet**](ReportsApi.md#accountsetsaccountsetidreportspdfget) | **GET** /accountsets/{accountSetId}/Reports/pdf |  |
| [**accountsetsAccountSetIdReportsPeriodGet**](ReportsApi.md#accountsetsaccountsetidreportsperiodget) | **GET** /accountsets/{accountSetId}/Reports/period |  |
| [**accountsetsAccountSetIdReportsProjectIncomeGet**](ReportsApi.md#accountsetsaccountsetidreportsprojectincomeget) | **GET** /accountsets/{accountSetId}/Reports/project-income |  |
| [**accountsetsAccountSetIdReportsTaxGet**](ReportsApi.md#accountsetsaccountsetidreportstaxget) | **GET** /accountsets/{accountSetId}/Reports/tax |  |
| [**accountsetsAccountSetIdReportsTrialBalanceGet**](ReportsApi.md#accountsetsaccountsetidreportstrialbalanceget) | **GET** /accountsets/{accountSetId}/Reports/trial-balance |  |



## accountsetsAccountSetIdReportsBalanceSheetDrilldownGet

> ReportDrilldownDto accountsetsAccountSetIdReportsBalanceSheetDrilldownGet(accountSetId, year, month, line)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsBalanceSheetDrilldownGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
    // number (optional)
    line: 56,
  } satisfies AccountsetsAccountSetIdReportsBalanceSheetDrilldownGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsBalanceSheetDrilldownGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |
| **line** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**ReportDrilldownDto**](ReportDrilldownDto.md)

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


## accountsetsAccountSetIdReportsBalanceSheetGet

> BalanceSheetDto accountsetsAccountSetIdReportsBalanceSheetGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsBalanceSheetGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsBalanceSheetGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsBalanceSheetGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**BalanceSheetDto**](BalanceSheetDto.md)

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


## accountsetsAccountSetIdReportsBalanceSheetPdfGet

> accountsetsAccountSetIdReportsBalanceSheetPdfGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsBalanceSheetPdfGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsBalanceSheetPdfGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsBalanceSheetPdfGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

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


## accountsetsAccountSetIdReportsBankJournalExportGet

> accountsetsAccountSetIdReportsBankJournalExportGet(accountSetId, startDate, endDate, accountId)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsBankJournalExportGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // Date (optional)
    startDate: 2013-10-20,
    // Date (optional)
    endDate: 2013-10-20,
    // string (optional)
    accountId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdReportsBankJournalExportGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsBankJournalExportGet(body);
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
| **startDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **endDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **accountId** | `string` |  | [Optional] [Defaults to `undefined`] |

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


## accountsetsAccountSetIdReportsBankJournalGet

> CashJournalDto accountsetsAccountSetIdReportsBankJournalGet(accountSetId, startDate, endDate, accountId)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsBankJournalGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // Date (optional)
    startDate: 2013-10-20,
    // Date (optional)
    endDate: 2013-10-20,
    // string (optional)
    accountId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdReportsBankJournalGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsBankJournalGet(body);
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
| **startDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **endDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **accountId** | `string` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**CashJournalDto**](CashJournalDto.md)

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


## accountsetsAccountSetIdReportsCashFlowAssistGet

> CashFlowDto accountsetsAccountSetIdReportsCashFlowAssistGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsCashFlowAssistGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsCashFlowAssistGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsCashFlowAssistGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**CashFlowDto**](CashFlowDto.md)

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


## accountsetsAccountSetIdReportsCashFlowFormulaGet

> CashFlowDto accountsetsAccountSetIdReportsCashFlowFormulaGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsCashFlowFormulaGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsCashFlowFormulaGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsCashFlowFormulaGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**CashFlowDto**](CashFlowDto.md)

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


## accountsetsAccountSetIdReportsCashFlowFormulasGet

> CashFlowFormulaSettingsDto accountsetsAccountSetIdReportsCashFlowFormulasGet(accountSetId)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsCashFlowFormulasGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdReportsCashFlowFormulasGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsCashFlowFormulasGet(body);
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

[**CashFlowFormulaSettingsDto**](CashFlowFormulaSettingsDto.md)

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


## accountsetsAccountSetIdReportsCashFlowFormulasPut

> CashFlowFormulaSettingsDto accountsetsAccountSetIdReportsCashFlowFormulasPut(accountSetId, saveCashFlowFormulasRequest)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsCashFlowFormulasPutRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // SaveCashFlowFormulasRequest
    saveCashFlowFormulasRequest: ...,
  } satisfies AccountsetsAccountSetIdReportsCashFlowFormulasPutRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsCashFlowFormulasPut(body);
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
| **saveCashFlowFormulasRequest** | [SaveCashFlowFormulasRequest](SaveCashFlowFormulasRequest.md) |  | |

### Return type

[**CashFlowFormulaSettingsDto**](CashFlowFormulaSettingsDto.md)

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


## accountsetsAccountSetIdReportsCashFlowGet

> CashFlowDto accountsetsAccountSetIdReportsCashFlowGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsCashFlowGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsCashFlowGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsCashFlowGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**CashFlowDto**](CashFlowDto.md)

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


## accountsetsAccountSetIdReportsCashFlowOpeningGet

> CashFlowOpeningDto accountsetsAccountSetIdReportsCashFlowOpeningGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsCashFlowOpeningGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsCashFlowOpeningGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsCashFlowOpeningGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**CashFlowOpeningDto**](CashFlowOpeningDto.md)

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


## accountsetsAccountSetIdReportsCashFlowQuarterGet

> CashFlowQuarterDto accountsetsAccountSetIdReportsCashFlowQuarterGet(accountSetId, year, quarter)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsCashFlowQuarterGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    quarter: 56,
  } satisfies AccountsetsAccountSetIdReportsCashFlowQuarterGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsCashFlowQuarterGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **quarter** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**CashFlowQuarterDto**](CashFlowQuarterDto.md)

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


## accountsetsAccountSetIdReportsCashFlowSupplementGet

> CashFlowSupplementDto accountsetsAccountSetIdReportsCashFlowSupplementGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsCashFlowSupplementGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsCashFlowSupplementGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsCashFlowSupplementGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**CashFlowSupplementDto**](CashFlowSupplementDto.md)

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


## accountsetsAccountSetIdReportsCashFlowWorkpaperGet

> CashFlowWorkpaperDto accountsetsAccountSetIdReportsCashFlowWorkpaperGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsCashFlowWorkpaperGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsCashFlowWorkpaperGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsCashFlowWorkpaperGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**CashFlowWorkpaperDto**](CashFlowWorkpaperDto.md)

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


## accountsetsAccountSetIdReportsCashJournalExportGet

> accountsetsAccountSetIdReportsCashJournalExportGet(accountSetId, startDate, endDate, accountId)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsCashJournalExportGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // Date (optional)
    startDate: 2013-10-20,
    // Date (optional)
    endDate: 2013-10-20,
    // string (optional)
    accountId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdReportsCashJournalExportGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsCashJournalExportGet(body);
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
| **startDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **endDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **accountId** | `string` |  | [Optional] [Defaults to `undefined`] |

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


## accountsetsAccountSetIdReportsCashJournalGet

> CashJournalDto accountsetsAccountSetIdReportsCashJournalGet(accountSetId, startDate, endDate, accountId)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsCashJournalGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // Date (optional)
    startDate: 2013-10-20,
    // Date (optional)
    endDate: 2013-10-20,
    // string (optional)
    accountId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdReportsCashJournalGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsCashJournalGet(body);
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
| **startDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **endDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **accountId** | `string` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**CashJournalDto**](CashJournalDto.md)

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


## accountsetsAccountSetIdReportsDepartmentIncomeGet

> DepartmentIncomeDto accountsetsAccountSetIdReportsDepartmentIncomeGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsDepartmentIncomeGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsDepartmentIncomeGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsDepartmentIncomeGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**DepartmentIncomeDto**](DepartmentIncomeDto.md)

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


## accountsetsAccountSetIdReportsEquityChangeGet

> EquityChangeDto accountsetsAccountSetIdReportsEquityChangeGet(accountSetId, year)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsEquityChangeGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
  } satisfies AccountsetsAccountSetIdReportsEquityChangeGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsEquityChangeGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**EquityChangeDto**](EquityChangeDto.md)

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


## accountsetsAccountSetIdReportsExpenseDetailGet

> ExpenseDetailDto accountsetsAccountSetIdReportsExpenseDetailGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsExpenseDetailGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsExpenseDetailGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsExpenseDetailGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**ExpenseDetailDto**](ExpenseDetailDto.md)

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


## accountsetsAccountSetIdReportsExportGet

> accountsetsAccountSetIdReportsExportGet(accountSetId, kind, year, month, quarter, method, showQtyAmount, currencyId)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsExportGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string (optional)
    kind: kind_example,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
    // number (optional)
    quarter: 56,
    // string (optional)
    method: method_example,
    // boolean (optional)
    showQtyAmount: true,
    // string (optional)
    currencyId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdReportsExportGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsExportGet(body);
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
| **kind** | `string` |  | [Optional] [Defaults to `undefined`] |
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |
| **quarter** | `number` |  | [Optional] [Defaults to `undefined`] |
| **method** | `string` |  | [Optional] [Defaults to `undefined`] |
| **showQtyAmount** | `boolean` |  | [Optional] [Defaults to `undefined`] |
| **currencyId** | `string` |  | [Optional] [Defaults to `undefined`] |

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


## accountsetsAccountSetIdReportsFinancialSummaryGet

> FinancialSummaryDto accountsetsAccountSetIdReportsFinancialSummaryGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsFinancialSummaryGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsFinancialSummaryGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsFinancialSummaryGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**FinancialSummaryDto**](FinancialSummaryDto.md)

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


## accountsetsAccountSetIdReportsIncomeQuarterGet

> IncomeStatementQuarterDto accountsetsAccountSetIdReportsIncomeQuarterGet(accountSetId, year, quarter)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsIncomeQuarterGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    quarter: 56,
  } satisfies AccountsetsAccountSetIdReportsIncomeQuarterGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsIncomeQuarterGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **quarter** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**IncomeStatementQuarterDto**](IncomeStatementQuarterDto.md)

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


## accountsetsAccountSetIdReportsIncomeStatementDrilldownGet

> ReportDrilldownDto accountsetsAccountSetIdReportsIncomeStatementDrilldownGet(accountSetId, year, month, line)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsIncomeStatementDrilldownGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
    // number (optional)
    line: 56,
  } satisfies AccountsetsAccountSetIdReportsIncomeStatementDrilldownGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsIncomeStatementDrilldownGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |
| **line** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**ReportDrilldownDto**](ReportDrilldownDto.md)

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


## accountsetsAccountSetIdReportsIncomeStatementGet

> IncomeStatementDto accountsetsAccountSetIdReportsIncomeStatementGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsIncomeStatementGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsIncomeStatementGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsIncomeStatementGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**IncomeStatementDto**](IncomeStatementDto.md)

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


## accountsetsAccountSetIdReportsPdfGet

> accountsetsAccountSetIdReportsPdfGet(accountSetId, kind, year, month, quarter, startDate, endDate, accountFrom, accountTo, minLevel, maxLevel, hideZeroBalance, hideNoActivity, showQtyAmount, method, showLastYear, currencyId, accountId)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsPdfGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string (optional)
    kind: kind_example,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
    // number (optional)
    quarter: 56,
    // Date (optional)
    startDate: 2013-10-20,
    // Date (optional)
    endDate: 2013-10-20,
    // string (optional)
    accountFrom: accountFrom_example,
    // string (optional)
    accountTo: accountTo_example,
    // number (optional)
    minLevel: 56,
    // number (optional)
    maxLevel: 56,
    // boolean (optional)
    hideZeroBalance: true,
    // boolean (optional)
    hideNoActivity: true,
    // boolean (optional)
    showQtyAmount: true,
    // string (optional)
    method: method_example,
    // boolean (optional)
    showLastYear: true,
    // string (optional)
    currencyId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // string (optional)
    accountId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdReportsPdfGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsPdfGet(body);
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
| **kind** | `string` |  | [Optional] [Defaults to `undefined`] |
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |
| **quarter** | `number` |  | [Optional] [Defaults to `undefined`] |
| **startDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **endDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **accountFrom** | `string` |  | [Optional] [Defaults to `undefined`] |
| **accountTo** | `string` |  | [Optional] [Defaults to `undefined`] |
| **minLevel** | `number` |  | [Optional] [Defaults to `undefined`] |
| **maxLevel** | `number` |  | [Optional] [Defaults to `undefined`] |
| **hideZeroBalance** | `boolean` |  | [Optional] [Defaults to `undefined`] |
| **hideNoActivity** | `boolean` |  | [Optional] [Defaults to `undefined`] |
| **showQtyAmount** | `boolean` |  | [Optional] [Defaults to `undefined`] |
| **method** | `string` |  | [Optional] [Defaults to `undefined`] |
| **showLastYear** | `boolean` |  | [Optional] [Defaults to `false`] |
| **currencyId** | `string` |  | [Optional] [Defaults to `undefined`] |
| **accountId** | `string` |  | [Optional] [Defaults to `undefined`] |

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


## accountsetsAccountSetIdReportsPeriodGet

> ReportPeriodDto accountsetsAccountSetIdReportsPeriodGet(accountSetId)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsPeriodGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdReportsPeriodGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsPeriodGet(body);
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

[**ReportPeriodDto**](ReportPeriodDto.md)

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


## accountsetsAccountSetIdReportsProjectIncomeGet

> ProjectIncomeDto accountsetsAccountSetIdReportsProjectIncomeGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsProjectIncomeGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsProjectIncomeGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsProjectIncomeGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**ProjectIncomeDto**](ProjectIncomeDto.md)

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


## accountsetsAccountSetIdReportsTaxGet

> TaxStatisticsDto accountsetsAccountSetIdReportsTaxGet(accountSetId, year, month)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsTaxGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // number (optional)
    year: 56,
    // number (optional)
    month: 56,
  } satisfies AccountsetsAccountSetIdReportsTaxGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsTaxGet(body);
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
| **year** | `number` |  | [Optional] [Defaults to `undefined`] |
| **month** | `number` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**TaxStatisticsDto**](TaxStatisticsDto.md)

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


## accountsetsAccountSetIdReportsTrialBalanceGet

> TrialBalanceDto accountsetsAccountSetIdReportsTrialBalanceGet(accountSetId, startDate, endDate, accountFrom, accountTo, minLevel, maxLevel, hideZeroBalance, hideNoActivity, showQtyAmount, currencyId)



### Example

```ts
import {
  Configuration,
  ReportsApi,
} from '';
import type { AccountsetsAccountSetIdReportsTrialBalanceGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new ReportsApi();

  const body = {
    // string
    accountSetId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
    // Date (optional)
    startDate: 2013-10-20,
    // Date (optional)
    endDate: 2013-10-20,
    // string (optional)
    accountFrom: accountFrom_example,
    // string (optional)
    accountTo: accountTo_example,
    // number (optional)
    minLevel: 56,
    // number (optional)
    maxLevel: 56,
    // boolean (optional)
    hideZeroBalance: true,
    // boolean (optional)
    hideNoActivity: true,
    // boolean (optional)
    showQtyAmount: true,
    // string (optional)
    currencyId: 38400000-8cf0-11bd-b23e-10b96e4ef00d,
  } satisfies AccountsetsAccountSetIdReportsTrialBalanceGetRequest;

  try {
    const data = await api.accountsetsAccountSetIdReportsTrialBalanceGet(body);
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
| **startDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **endDate** | `Date` |  | [Optional] [Defaults to `undefined`] |
| **accountFrom** | `string` |  | [Optional] [Defaults to `undefined`] |
| **accountTo** | `string` |  | [Optional] [Defaults to `undefined`] |
| **minLevel** | `number` |  | [Optional] [Defaults to `undefined`] |
| **maxLevel** | `number` |  | [Optional] [Defaults to `undefined`] |
| **hideZeroBalance** | `boolean` |  | [Optional] [Defaults to `undefined`] |
| **hideNoActivity** | `boolean` |  | [Optional] [Defaults to `undefined`] |
| **showQtyAmount** | `boolean` |  | [Optional] [Defaults to `undefined`] |
| **currencyId** | `string` |  | [Optional] [Defaults to `undefined`] |

### Return type

[**TrialBalanceDto**](TrialBalanceDto.md)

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

