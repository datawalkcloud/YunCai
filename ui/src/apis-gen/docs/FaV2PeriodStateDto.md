
# FaV2PeriodStateDto


## Properties

Name | Type
------------ | -------------
`period` | number
`state` | number
`inputRevision` | number
`sealedAt` | Date
`runCount` | number
`activeRunId` | string

## Example

```typescript
import type { FaV2PeriodStateDto } from ''

// TODO: Update the object below with actual values
const example = {
  "period": null,
  "state": null,
  "inputRevision": null,
  "sealedAt": null,
  "runCount": null,
  "activeRunId": null,
} satisfies FaV2PeriodStateDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2PeriodStateDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


