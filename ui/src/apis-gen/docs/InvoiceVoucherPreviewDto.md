
# InvoiceVoucherPreviewDto


## Properties

Name | Type
------------ | -------------
`invoiceId` | string
`templateName` | string
`counterAccountId` | string
`subjectAccountId` | string
`taxAccountId` | string
`counterAccountText` | string
`subjectAccountText` | string
`taxAccountText` | string

## Example

```typescript
import type { InvoiceVoucherPreviewDto } from ''

// TODO: Update the object below with actual values
const example = {
  "invoiceId": null,
  "templateName": null,
  "counterAccountId": null,
  "subjectAccountId": null,
  "taxAccountId": null,
  "counterAccountText": null,
  "subjectAccountText": null,
  "taxAccountText": null,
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


