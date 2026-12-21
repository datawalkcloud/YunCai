
# InvoiceVoucherPreviewDto


## Properties

Name | Type
------------ | -------------
`invoiceId` | string
`invoiceNo` | string
`partnerName` | string
`issueDate` | Date
`direction` | number
`amount` | number
`tax` | number
`totalWithTax` | number
`eligible` | boolean
`ineligibleReason` | string
`templateName` | string
`counterAccountId` | string
`subjectAccountId` | string
`taxAccountId` | string
`counterAccountText` | string
`subjectAccountText` | string
`taxAccountText` | string
`reason` | string
`entries` | [Array&lt;InvoiceVoucherEntryPreviewDto&gt;](InvoiceVoucherEntryPreviewDto.md)

## Example

```typescript
import type { InvoiceVoucherPreviewDto } from ''

// TODO: Update the object below with actual values
const example = {
  "invoiceId": null,
  "invoiceNo": null,
  "partnerName": null,
  "issueDate": null,
  "direction": null,
  "amount": null,
  "tax": null,
  "totalWithTax": null,
  "eligible": null,
  "ineligibleReason": null,
  "templateName": null,
  "counterAccountId": null,
  "subjectAccountId": null,
  "taxAccountId": null,
  "counterAccountText": null,
  "subjectAccountText": null,
  "taxAccountText": null,
  "reason": null,
  "entries": null,
} satisfies InvoiceVoucherPreviewDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as InvoiceVoucherPreviewDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


