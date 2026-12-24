
# CopyAccountSetRequest


## Properties

Name | Type
------------ | -------------
`name` | string
`companyName` | string
`mode` | number
`startYear` | number
`startMonth` | number
`includePartners` | boolean
`includeEmployees` | boolean

## Example

```typescript
import type { CopyAccountSetRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "name": null,
  "companyName": null,
  "mode": null,
  "startYear": null,
  "startMonth": null,
  "includePartners": null,
  "includeEmployees": null,
} satisfies CopyAccountSetRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as CopyAccountSetRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


