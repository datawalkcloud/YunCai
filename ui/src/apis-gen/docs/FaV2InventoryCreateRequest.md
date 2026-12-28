
# FaV2InventoryCreateRequest


## Properties

Name | Type
------------ | -------------
`title` | string
`period` | number
`deptFilter` | string
`locationFilter` | string
`remark` | string

## Example

```typescript
import type { FaV2InventoryCreateRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "title": null,
  "period": null,
  "deptFilter": null,
  "locationFilter": null,
  "remark": null,
} satisfies FaV2InventoryCreateRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2InventoryCreateRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


