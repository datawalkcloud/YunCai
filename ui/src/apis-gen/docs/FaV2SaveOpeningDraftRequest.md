
# FaV2SaveOpeningDraftRequest


## Properties

Name | Type
------------ | -------------
`startPeriod` | number
`expectedRevision` | number
`sourceToken` | string
`mappings` | [Array&lt;FaV2AccountMapping&gt;](FaV2AccountMapping.md)
`cards` | [Array&lt;FaV2OpeningCardInput&gt;](FaV2OpeningCardInput.md)
`noAssets` | boolean

## Example

```typescript
import type { FaV2SaveOpeningDraftRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "startPeriod": null,
  "expectedRevision": null,
  "sourceToken": null,
  "mappings": null,
  "cards": null,
  "noAssets": null,
} satisfies FaV2SaveOpeningDraftRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2SaveOpeningDraftRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


