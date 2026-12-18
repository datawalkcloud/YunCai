
# InsightsSummaryDto


## Properties

Name | Type
------------ | -------------
`totalUsers` | number
`newUsers` | number
`activeUsers` | number
`silentUsers` | number
`disabledUsers` | number
`activeToday` | number
`active7Days` | number
`active30Days` | number
`stickinessDauMau` | number
`totalTenants` | number
`newTenants` | number
`totalMembers` | number
`avgMembersPerTenant` | number

## Example

```typescript
import type { InsightsSummaryDto } from ''

// TODO: Update the object below with actual values
const example = {
  "totalUsers": null,
  "newUsers": null,
  "activeUsers": null,
  "silentUsers": null,
  "disabledUsers": null,
  "activeToday": null,
  "active7Days": null,
  "active30Days": null,
  "stickinessDauMau": null,
  "totalTenants": null,
  "newTenants": null,
  "totalMembers": null,
  "avgMembersPerTenant": null,
} satisfies InsightsSummaryDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as InsightsSummaryDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


