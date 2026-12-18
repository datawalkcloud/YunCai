
# CreateInvoiceVoucherTemplateRequest


## Properties

Name | Type
------------ | -------------
`name` | string
`direction` | number
`goodsKeywords` | string
`partnerKeywords` | string
`typeKeywords` | string
`counterAccountId` | string
`subjectAccountId` | string
`taxAccountId` | string
`priority` | number

## Example

```typescript
import type { CreateInvoiceVoucherTemplateRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "name": null,
  "direction": null,
  "goodsKeywords": null,
  "partnerKeywords": null,
  "typeKeywords": null,
  "counterAccountId": null,
  "subjectAccountId": null,
  "taxAccountId": null,
  "priority": null,
} satisfies CreateInvoiceVoucherTemplateRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as CreateInvoiceVoucherTemplateRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


