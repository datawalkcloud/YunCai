
# FaV2InventorySummaryDto


## Properties

Name | Type
------------ | -------------
`id` | string
`title` | string
`period` | number
`status` | number
`frozenAt` | Date
`reviewedAt` | Date
`finishedAt` | Date
`lineCount` | number
`differenceCount` | number
`pendingReviewCount` | number
`revision` | number

## Example

```typescript
import type { FaV2InventorySummaryDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "title": null,
  "period": null,
  "status": null,
  "frozenAt": null,
  "reviewedAt": null,
  "finishedAt": null,
  "lineCount": null,
  "differenceCount": null,
  "pendingReviewCount": null,
  "revision": null,
} satisfies FaV2InventorySummaryDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2InventorySummaryDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


