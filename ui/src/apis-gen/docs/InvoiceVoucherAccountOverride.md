
# InvoiceVoucherAccountOverride


## Properties

Name | Type
------------ | -------------
`invoiceId` | string
`counterAccountId` | string
`subjectAccountId` | string
`taxAccountId` | string

## Example

```typescript
import type { InvoiceVoucherAccountOverride } from ''

// TODO: Update the object below with actual values
const example = {
  "invoiceId": null,
  "counterAccountId": null,
  "subjectAccountId": null,
  "taxAccountId": null,
} satisfies InvoiceVoucherAccountOverride

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as InvoiceVoucherAccountOverride
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


