
# FaV2GlPreviewDto


## Properties

Name | Type
------------ | -------------
`batchId` | string
`revision` | number
`trialDebit` | number
`trialCredit` | number
`trialDifference` | number
`proposalToken` | string
`proposals` | [Array&lt;FaV2GlProposalDto&gt;](FaV2GlProposalDto.md)

## Example

```typescript
import type { FaV2GlPreviewDto } from ''

// TODO: Update the object below with actual values
const example = {
  "batchId": null,
  "revision": null,
  "trialDebit": null,
  "trialCredit": null,
  "trialDifference": null,
  "proposalToken": null,
  "proposals": null,
} satisfies FaV2GlPreviewDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2GlPreviewDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


