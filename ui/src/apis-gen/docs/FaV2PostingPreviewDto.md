
# FaV2PostingPreviewDto


## Properties

Name | Type
------------ | -------------
`period` | number
`sources` | [Array&lt;FaV2PostingSourceDto&gt;](FaV2PostingSourceDto.md)
`totalDebit` | number
`totalCredit` | number
`blockingErrors` | [Array&lt;FaV2RowError&gt;](FaV2RowError.md)

## Example

```typescript
import type { FaV2PostingPreviewDto } from ''

// TODO: Update the object below with actual values
const example = {
  "period": null,
  "sources": null,
  "totalDebit": null,
  "totalCredit": null,
  "blockingErrors": null,
} satisfies FaV2PostingPreviewDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2PostingPreviewDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


