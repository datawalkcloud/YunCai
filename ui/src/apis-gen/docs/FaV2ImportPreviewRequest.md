
# FaV2ImportPreviewRequest


## Properties

Name | Type
------------ | -------------
`batchId` | string
`expectedRevision` | number
`startPeriod` | number
`rows` | [Array&lt;FaV2OpeningCardInput&gt;](FaV2OpeningCardInput.md)

## Example

```typescript
import type { FaV2ImportPreviewRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "batchId": null,
  "expectedRevision": null,
  "startPeriod": null,
  "rows": null,
} satisfies FaV2ImportPreviewRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2ImportPreviewRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


