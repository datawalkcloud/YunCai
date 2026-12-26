
# FixedAssetCategoryDto


## Properties

Name | Type
------------ | -------------
`id` | string
`code` | string
`name` | string
`method` | number
`methodText` | string
`attrText` | string
`subjectAccountId` | string
`subjectCode` | string
`subjectName` | string
`months` | number
`residualRate` | number
`remark` | string

## Example

```typescript
import type { FixedAssetCategoryDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "code": null,
  "name": null,
  "method": null,
  "methodText": null,
  "attrText": null,
  "subjectAccountId": null,
  "subjectCode": null,
  "subjectName": null,
  "months": null,
  "residualRate": null,
  "remark": null,
} satisfies FixedAssetCategoryDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FixedAssetCategoryDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


