
# AssetInventoryDto


## Properties

Name | Type
------------ | -------------
`id` | string
`title` | string
`period` | number
`status` | number
`statusText` | string
`initiator` | string
`remark` | string
`deptFilter` | string
`locationFilter` | string
`createdAt` | Date
`finishedAt` | Date
`lineCount` | number
`diffCount` | number
`lines` | [Array&lt;AssetInventoryLineDto&gt;](AssetInventoryLineDto.md)

## Example

```typescript
import type { AssetInventoryDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "title": null,
  "period": null,
  "status": null,
  "statusText": null,
  "initiator": null,
  "remark": null,
  "deptFilter": null,
  "locationFilter": null,
  "createdAt": null,
  "finishedAt": null,
  "lineCount": null,
  "diffCount": null,
  "lines": null,
} satisfies AssetInventoryDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as AssetInventoryDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


