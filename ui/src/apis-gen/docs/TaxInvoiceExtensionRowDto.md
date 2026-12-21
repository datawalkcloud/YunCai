
# TaxInvoiceExtensionRowDto


## Properties

Name | Type
------------ | -------------
`direction` | number
`invoiceType` | string
`issueDate` | string
`invoiceNo` | string
`partnerName` | string
`amount` | number
`tax` | number
`goodsName` | string
`raw` | string

## Example

```typescript
import type { TaxInvoiceExtensionRowDto } from ''

// TODO: Update the object below with actual values
const example = {
  "direction": null,
  "invoiceType": null,
  "issueDate": null,
  "invoiceNo": null,
  "partnerName": null,
  "amount": null,
  "tax": null,
  "goodsName": null,
  "raw": null,
} satisfies TaxInvoiceExtensionRowDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as TaxInvoiceExtensionRowDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


