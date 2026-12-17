
# UninvoicedVoucherBatchResultDto


## Properties

Name | Type
------------ | -------------
`created` | number
`skipped` | number
`failures` | [Array&lt;UninvoicedVoucherFailureDto&gt;](UninvoicedVoucherFailureDto.md)

## Example

```typescript
import type { UninvoicedVoucherBatchResultDto } from ''

// TODO: Update the object below with actual values
const example = {
  "created": null,
  "skipped": null,
  "failures": null,
} satisfies UninvoicedVoucherBatchResultDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as UninvoicedVoucherBatchResultDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


