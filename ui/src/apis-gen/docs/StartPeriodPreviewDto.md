
# StartPeriodPreviewDto


## Properties

Name | Type
------------ | -------------
`currentYear` | number
`currentMonth` | number
`currentPeriod` | string
`proposedYear` | number
`proposedMonth` | number
`proposedPeriod` | string
`allowed` | boolean
`hasWarning` | boolean
`checks` | [Array&lt;StartPeriodCheck&gt;](StartPeriodCheck.md)
`blockingReason` | string

## Example

```typescript
import type { StartPeriodPreviewDto } from ''

// TODO: Update the object below with actual values
const example = {
  "currentYear": null,
  "currentMonth": null,
  "currentPeriod": null,
  "proposedYear": null,
  "proposedMonth": null,
  "proposedPeriod": null,
  "allowed": null,
  "hasWarning": null,
  "checks": null,
  "blockingReason": null,
} satisfies StartPeriodPreviewDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as StartPeriodPreviewDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


