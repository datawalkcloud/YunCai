
# InvoiceVoucherBatchResultDto


## Properties

Name | Type
------------ | -------------
`created` | number
`skipped` | number
`failures` | [Array&lt;InvoiceVoucherFailureDto&gt;](InvoiceVoucherFailureDto.md)
`vouchers` | [Array&lt;InvoiceVoucherResultDto&gt;](InvoiceVoucherResultDto.md)

## Example

```typescript
import type { InvoiceVoucherBatchResultDto } from ''

// TODO: Update the object below with actual values
const example = {
  "created": null,
  "skipped": null,
  "failures": null,
  "vouchers": null,
} satisfies InvoiceVoucherBatchResultDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as InvoiceVoucherBatchResultDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


