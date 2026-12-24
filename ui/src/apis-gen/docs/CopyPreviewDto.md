
# CopyPreviewDto


## Properties

Name | Type
------------ | -------------
`sourceName` | string
`sourcePeriod` | string
`allowed` | boolean
`blockingReason` | string
`counts` | { [key: string]: number; }
`effectivePeriod` | string
`periodLocked` | boolean

## Example

```typescript
import type { CopyPreviewDto } from ''

// TODO: Update the object below with actual values
const example = {
  "sourceName": null,
  "sourcePeriod": null,
  "allowed": null,
  "blockingReason": null,
  "counts": null,
  "effectivePeriod": null,
  "periodLocked": null,
} satisfies CopyPreviewDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as CopyPreviewDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


