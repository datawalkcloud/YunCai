
# FaV2GlApplyDto


## Properties

Name | Type
------------ | -------------
`batchId` | string
`revision` | number
`writtenCount` | number
`skippedCount` | number
`applied` | Array&lt;string&gt;
`trialDebit` | number
`trialCredit` | number

## Example

```typescript
import type { FaV2GlApplyDto } from ''

// TODO: Update the object below with actual values
const example = {
  "batchId": null,
  "revision": null,
  "writtenCount": null,
  "skippedCount": null,
  "applied": null,
  "trialDebit": null,
  "trialCredit": null,
} satisfies FaV2GlApplyDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2GlApplyDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


