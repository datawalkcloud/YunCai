
# CreateAssetInventoryRequest


## Properties

Name | Type
------------ | -------------
`title` | string
`period` | number
`deptFilter` | string
`locationFilter` | string
`remark` | string
`initiator` | string

## Example

```typescript
import type { CreateAssetInventoryRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "title": null,
  "period": null,
  "deptFilter": null,
  "locationFilter": null,
  "remark": null,
  "initiator": null,
} satisfies CreateAssetInventoryRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as CreateAssetInventoryRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


