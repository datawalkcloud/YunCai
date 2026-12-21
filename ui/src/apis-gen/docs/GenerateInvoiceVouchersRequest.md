
# GenerateInvoiceVouchersRequest


## Properties

Name | Type
------------ | -------------
`ids` | Array&lt;string&gt;
`options` | [GenerateInvoiceVoucherRequest](GenerateInvoiceVoucherRequest.md)
`previewToken` | string
`overrides` | [Array&lt;InvoiceVoucherAccountOverride&gt;](InvoiceVoucherAccountOverride.md)

## Example

```typescript
import type { GenerateInvoiceVouchersRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "ids": null,
  "options": null,
  "previewToken": null,
  "overrides": null,
} satisfies GenerateInvoiceVouchersRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as GenerateInvoiceVouchersRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


