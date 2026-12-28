
# FaV2InventoryDetailDto


## Properties

Name | Type
------------ | -------------
`id` | string
`title` | string
`period` | number
`deptFilter` | string
`locationFilter` | string
`remark` | string
`status` | number
`frozenAt` | Date
`reviewedAt` | Date
`finishedAt` | Date
`revision` | number
`lines` | [Array&lt;FaV2InventoryLineDto&gt;](FaV2InventoryLineDto.md)

## Example

```typescript
import type { FaV2InventoryDetailDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "title": null,
  "period": null,
  "deptFilter": null,
  "locationFilter": null,
  "remark": null,
  "status": null,
  "frozenAt": null,
  "reviewedAt": null,
  "finishedAt": null,
  "revision": null,
  "lines": null,
} satisfies FaV2InventoryDetailDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2InventoryDetailDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


